using Goo;
using Phoenixml.Platform.Abstractions.Documents;
using Phoenixml.Platform.Editor.Xml;
using Phoenixml.Workbench.Commands;
using Phoenixml.Workbench.IO;
using Phoenixml.Workbench.Settings;
using Phoenixml.Workbench.ViewModels;
using GooTextDocument = Goo.TextDocument;
using PhoenixTextDocument = Phoenixml.Platform.Editor.Text.TextDocument;
using PlatformDocument = Phoenixml.Platform.Documents.Document;

Application.Configure(
    "Phoenixml Goo Prototype",
    "0.1.0",
    "com.endpointsystems.phoenixml.editor");

var shell = new PhoenixmlShell();
var window = new Window
{
    Title = "Phoenixml — Goo prototype",
    Size = new LayoutSize(1440, 920),
    Root = shell
};
shell.Attach(window);
Application.Run(window);

internal sealed class PhoenixmlShell : Cell, IDisposable
{
    private static readonly Color Background = Color.Rgb(11, 14, 20);
    private static readonly Color Sidebar = Color.Rgb(15, 19, 27);
    private static readonly Color Surface = Color.Rgb(19, 24, 34);
    private static readonly Color Raised = Color.Rgb(27, 33, 46);
    private static readonly Color Border = Color.Rgb(45, 53, 69);
    private static readonly Color TextPrimary = Color.Rgb(231, 235, 243);
    private static readonly Color TextMuted = Color.Rgb(142, 153, 172);
    private static readonly Color TextFaint = Color.Rgb(91, 103, 123);
    private static readonly Color Accent = Color.Rgb(241, 109, 74);
    private static readonly Color AccentSoft = Color.Rgb(67, 34, 30);
    private static readonly Color Green = Color.Rgb(87, 205, 146);
    private static readonly Color Amber = Color.Rgb(238, 183, 89);
    private static readonly Color Purple = Color.Rgb(177, 132, 240);
    private static readonly Color Blue = Color.Rgb(105, 174, 236);

    private readonly EditorState state = new();
    private readonly EditorSettingsStore settings = new();
    private readonly Dictionary<PlatformDocument, EditorBuffer> editors = [];
    private string activeSidebar = "Files";
    private string activePane = "Outline";
    private bool validationVisible;
    private bool hasResults;
    private int editorZoom = 100;
    private bool compactLayout;
    private DocumentTab? pendingClose;
    private Window? window;

    public PhoenixmlShell()
    {
        state.OpenDocument(new PhoenixTextDocument(
            DocumentId.New(), null, "catalog.xquery", DocumentKind.XQuery,
            string.Join('\n', QueryCode().Select(line => line.Code))));
        state.OpenDocument(new PhoenixTextDocument(
            DocumentId.New(), null, "prices.xquery", DocumentKind.XQuery,
            string.Join('\n', PriceCode().Select(line => line.Code))));
        state.OpenDocument(new PhoenixTextDocument(
            DocumentId.New(), null, "catalog.xsd", DocumentKind.Xml,
            string.Join('\n', SchemaCode().Select(line => line.Code))));
        state.ActiveTab = state.Tabs[0];

        state.TabAdded += OnTabAdded;
        state.TabClosed += OnTabClosed;
        state.ActiveTabChanged += OnActiveTabChanged;
        state.ActiveDocumentChanged += OnActiveDocumentChanged;
        _ = settings.LoadAsync(CancellationToken.None);
    }

    internal void Attach(Window owner) => window = owner;

    public void Dispose()
    {
        state.TabAdded -= OnTabAdded;
        state.TabClosed -= OnTabClosed;
        state.ActiveTabChanged -= OnActiveTabChanged;
        state.ActiveDocumentChanged -= OnActiveDocumentChanged;
        foreach (var editor in editors.Values)
            editor.Dispose();
        editors.Clear();
    }

    protected override Blob Build() => new Column
    {
        Width = Length.Percent(100),
        Height = Length.Percent(100),
        MinWidth = 720,
        MinHeight = 600,
        BackgroundColor = Background,
        Children =
        [
            TopBar(),
            new Row
            {
                Flex = 1,
                MinWidth = 0,
                MinHeight = 0,
                Children =
                [
                    ActivityRail(),
                    SidePanel(),
                    Workspace()
                ]
            },
            StatusBar(),
            CloseConfirmation()
        ]
    };

    private Blob TopBar() => new Column
    {
        Width = Length.Percent(100),
        BackgroundColor = Sidebar,
        BorderWidth = new Edges { Bottom = 1 },
        BorderColor = Border,
        Children =
        [
            new Row
            {
                Height = 58,
                Padding = new Edges(0, 18),
                Gap = 16,
                AlignItems = AlignItems.Center,
                Children =
                [
                    BrandMark(),
                    Label("Phoenixml", 15, TextPrimary, 700),
                    Label("/", 13, TextFaint),
                    Label("catalog-service", 13, TextMuted),
                    Spacer(),
                    CommandButton("Open", OpenAsync),
                    CommandButton("Save", SaveAsync),
                    CommandButton("Save as", SaveAsAsync),
                    ToolbarIcon("⌕", "Search"),
                    ZoomControls(),
                    ToolbarIcon(compactLayout ? "⊞" : "▣", "Compact layout", () =>
                    {
                        compactLayout = !compactLayout;
                        Rebuild();
                    }),
                    new Container { Width = 1, Height = 22, BackgroundColor = Border },
                    new Row
                    {
                        Height = 34,
                        Padding = new Edges(0, 13),
                        Gap = 8,
                        AlignItems = AlignItems.Center,
                        BackgroundColor = Accent,
                        BorderRadius = 7,
                        HoverStyle = new Style { BackgroundColor = Color.Rgb(255, 127, 91) },
                        OnClick = (Action)(() =>
                        {
                            hasResults = true;
                            Rebuild();
                        }),
                        Children =
                        [
                            Label("▶", 13, Color.White, 700),
                            Label("Run query", 12, Color.White, 650)
                        ]
                    }
                ]
            },
            new Row
            {
                Height = 36,
                Padding = new Edges(0, 18),
                Gap = 22,
                AlignItems = AlignItems.Center,
                BackgroundColor = Surface,
                Children =
                [
                    Menu("File"),
                    Menu("Edit"),
                    Menu("View"),
                    Menu("Navigate"),
                    Menu("Transform"),
                    Menu("Debug"),
                    Menu("Help"),
                    Spacer(),
                    Label("⌘ K", 11, TextFaint, 500)
                ]
            }
        ]
    };

    private Blob ActivityRail() => new Column
    {
        Width = 58,
        Height = Length.Percent(100),
        Padding = new Edges(14, 0),
        Gap = 8,
        AlignItems = AlignItems.Center,
        BackgroundColor = Sidebar,
        BorderWidth = new Edges { Right = 1 },
        BorderColor = Border,
        Children =
        [
            RailButton("▦", "Files"),
            RailButton("⌕", "Search"),
            RailButton("◇", "Outline"),
            RailButton("⚡", "Debug"),
            Spacer(),
            RailButton("?", "Help")
        ]
    };

    private Blob SidePanel() => new Column
    {
        Width = compactLayout ? 190 : 256,
        Height = Length.Percent(100),
        BackgroundColor = Sidebar,
        BorderWidth = new Edges { Right = 1 },
        BorderColor = Border,
        Children =
        [
            new Row
            {
                Height = 44,
                Padding = new Edges(0, 16),
                AlignItems = AlignItems.Center,
                Children =
                [
                    Label(activeSidebar.ToUpperInvariant(), 10, TextMuted, 750),
                    Spacer(),
                    Label("＋", 17, TextMuted, 400),
                    new Container { Width = 10 },
                    Label("···", 15, TextMuted)
                ]
            },
            activeSidebar switch
            {
                "Search" => SearchSidebar(),
                "Outline" => OutlineSidebar(),
                "Debug" => DebugSidebar(),
                "Help" => HelpSidebar(),
                _ => FilesSidebar()
            }
        ]
    };

    private Blob FilesSidebar() => new Column
    {
        Flex = 1,
        MinHeight = 0,
        Padding = new Edges(6, 8),
        Gap = 2,
        Children =
        [
            TreeRow("⌄", "catalog-service", 0, true, TextPrimary),
            TreeRow("⌄", "modules", 1, true),
            TreeRow("◇", "search.xqm", 2, false, Blue),
            TreeRow("◇", "facets.xqm", 2, false, Purple),
            TreeRow("⌄", "queries", 1, true),
            .. state.Tabs.Select(tab => FileRow(tab.Document)),
            TreeRow("⌄", "schemas", 1, true),
            TreeRow("⌄", "resources", 1, true),
            TreeRow("◇", "sample-catalog.xml", 2, false, Green),
            TreeRow("◇", "README.md", 2, false, TextMuted),
            Spacer(),
            new Container
            {
                Margin = new Edges(8, 8, 10, 8),
                Padding = 12,
                Gap = 7,
                BackgroundColor = Surface,
                BorderWidth = 1,
                BorderColor = Border,
                BorderRadius = 10,
                Children =
                [
                    Label("WORKSPACE", 9, TextFaint, 750),
                    Label("Local project · 8 files", 11, TextMuted),
                    Label("Language server ready", 11, Green, 600)
                ]
            }
        ]
    };

    private Blob SearchSidebar() => new Column
    {
        Flex = 1,
        Padding = 12,
        Gap = 12,
        Children =
        [
            SearchField("Search files and symbols…"),
            Label("RECENT SEARCHES", 9, TextFaint, 750),
            ResultRow("catalog", "queries/catalog.xquery", "3"),
            ResultRow("price()", "queries/prices.xquery", "7"),
            ResultRow("product", "resources/sample-catalog.xml", "24")
        ]
    };

    private Blob OutlineSidebar() => new Column
    {
        Flex = 1,
        Padding = 10,
        Gap = 4,
        Children =
        [
            OutlineRow("declare function local:search", 0, "ƒ", Purple),
            OutlineRow("declare function local:facets", 0, "ƒ", Purple),
            OutlineRow("products", 0, "{}", Green),
            OutlineRow("filter", 1, "◇", Blue),
            OutlineRow("order", 1, "◇", Blue),
            OutlineRow("return", 1, "→", Amber)
        ]
    };

    private Blob DebugSidebar() => new Column
    {
        Flex = 1,
        Padding = 12,
        Gap = 14,
        Children =
        [
            PanelHeading("SESSION"),
            StatusCard("Not running", "Run a query to begin debugging.", TextMuted),
            PanelHeading("BREAKPOINTS"),
            new Row
            {
                Padding = 8,
                Gap = 8,
                AlignItems = AlignItems.Center,
                Children = [Label("●", 11, Accent), Label("catalog.xquery:18", 11, TextMuted)]
            }
        ]
    };

    private Blob HelpSidebar() => new Column
    {
        Flex = 1,
        Padding = 12,
        Gap = 12,
        Children =
        [
            StatusCard("Goo prototype", "A visual spike for the Phoenixml editor shell.", Accent),
            PanelHeading("TRY"),
            Label("Switch files, sidebars, and right-hand panes.", 12, TextMuted),
            Label("Run a query, validate the document, or trigger search.", 12, TextMuted)
        ]
    };

    private Blob Workspace() => new Column
    {
        Flex = 1,
        MinWidth = 0,
        MinHeight = 0,
        BackgroundColor = Background,
        Children =
        [
            TabBar(),
            Breadcrumb(),
            new Row
            {
                Flex = 1,
                MinWidth = 0,
                MinHeight = 0,
                Children =
                [
                    EditorCanvas(),
                    compactLayout ? new Container() : Inspector()
                ]
            }
        ]
    };

    private Blob TabBar() => new Row
    {
        Height = 40,
        BackgroundColor = Sidebar,
        BorderWidth = new Edges { Bottom = 1 },
        BorderColor = Border,
        Children =
        [
            .. state.Tabs.Select(DocumentTab),
            Spacer(),
            new Row
            {
                Padding = new Edges(0, 14),
                AlignItems = AlignItems.Center,
                Children = [Label("SPLIT", 9, TextFaint, 700)]
            }
        ]
    };

    private Blob Breadcrumb() => new Row
    {
        Height = 34,
        Padding = new Edges(0, 16),
        Gap = 8,
        AlignItems = AlignItems.Center,
        BackgroundColor = Background,
        BorderWidth = new Edges { Bottom = 1 },
        BorderColor = Color.Rgb(28, 34, 46),
        Children =
        [
            Label("queries", 11, TextMuted),
            Label("›", 13, TextFaint),
            Label(state.ActiveTab?.Title ?? "No document", 11, TextPrimary, 600),
            Label("›", 13, TextFaint),
            Label(state.ActiveDocument?.Kind is DocumentKind.XQuery or DocumentKind.Xslt ? "local:search" : "schema", 11, TextMuted)
        ]
    };

    private Blob EditorCanvas() => new Column
    {
        Flex = 1,
        MinWidth = 0,
        MinHeight = 0,
        BackgroundColor = Background,
        Children =
        [
            new Row
            {
                Flex = 1,
                MinWidth = 0,
                MinHeight = 0,
                Children =
                [
                    ActiveEditor()
                ]
            },
            validationVisible ? ValidationBanner() : new Container(),
            QueryBar()
        ]
    };

    private Blob QueryBar() => new Column
    {
        Height = 118,
        MinWidth = 0,
        BackgroundColor = Surface,
        BorderWidth = new Edges { Top = 1 },
        BorderColor = Border,
        Children =
        [
            new Row
            {
                Height = 42,
                Padding = new Edges(0, 16),
                Gap = 10,
                AlignItems = AlignItems.Center,
                Children =
                [
                    Label(hasResults ? "RESULT" : "QUERY PREVIEW", 9, hasResults ? Green : TextFaint, 750),
                    Spacer(),
                    hasResults ? Label("8 items · 12 ms", 11, Green, 600) : new Container(),
                    GhostButton("Validate", () =>
                    {
                        validationVisible = !validationVisible;
                        Rebuild();
                    }),
                    GhostButton("Clear", () =>
                    {
                        hasResults = false;
                        validationVisible = false;
                        Rebuild();
                    })
                ]
            },
            new Row
            {
                Flex = 1,
                Padding = new Edges(0, 16, 10, 16),
                Gap = 8,
                AlignItems = AlignItems.Center,
                Children =
                [
                    ResultCard("Collections", hasResults ? "8" : "—", Green),
                    ResultCard("Documents", hasResults ? "24" : "—", Blue),
                    ResultCard("Execution", hasResults ? "12 ms" : "—", Purple),
                    Spacer(),
                    Label(hasResults ? "Last run · complete" : "Ready to evaluate", 11, TextFaint)
                ]
            }
        ]
    };

    private Blob Inspector() => new Column
    {
        Width = 286,
        Height = Length.Percent(100),
        BackgroundColor = Sidebar,
        BorderWidth = new Edges { Left = 1 },
        BorderColor = Border,
        Children =
        [
            new Row
            {
                Height = 42,
                Padding = 4,
                Gap = 2,
                Children =
                [
                    InspectorTab("Outline"),
                    InspectorTab("Details"),
                    InspectorTab("Problems")
                ]
            },
            activePane switch
            {
                "Details" => DetailsPanel(),
                "Problems" => ProblemsPanel(),
                _ => OutlinePanel()
            }
        ]
    };

    private Blob OutlinePanel() => new Column
    {
        Flex = 1,
        Padding = 12,
        Gap = 5,
        Children =
        [
            PanelHeading("OUTLINE"),
            OutlineCard("local:search", "function", Purple),
            OutlineCard("local:facet", "function", Purple),
            OutlineCard("$products", "variable", Green),
            OutlineCard("return", "expression", Amber),
            Spacer(),
            PanelHeading("DOCUMENT"),
            new Row
            {
                Gap = 8,
                AlignItems = AlignItems.Center,
                Children = [Label("●", 10, Green), Label("Schema valid", 11, TextMuted)]
            },
            Label("XQuery 3.1 · UTF-8", 10, TextFaint)
        ]
    };

    private Blob DetailsPanel() => new Column
    {
        Flex = 1,
        Padding = 14,
        Gap = 12,
        Children =
        [
            PanelHeading("SELECTION"),
            StatusCard("local:search", "Function · lines 5–18", Purple),
            DetailRow("Returns", "element()"),
            DetailRow("Parameters", "2"),
            DetailRow("References", "4"),
            PanelHeading("ACTIONS"),
            GhostButton("Find references", () => SetPane("Problems")),
            GhostButton("Rename symbol", () => SetNotice("Rename"))
        ]
    };

    private Blob ProblemsPanel() => new Column
    {
        Flex = 1,
        Padding = 14,
        Gap = 10,
        Children =
        [
            PanelHeading("PROBLEMS"),
            StatusCard("No errors", "The active document passed schema and static analysis.", Green),
            new Row
            {
                Gap = 7,
                AlignItems = AlignItems.Center,
                Children =
                [
                    Label("⚠", 12, Amber),
                    Label("1 performance hint", 11, TextMuted)
                ]
            },
            Label("Consider moving the collection lookup outside the predicate loop.", 11, TextFaint)
        ]
    };

    private Blob ValidationBanner() => new Row
    {
        Height = 42,
        Padding = new Edges(0, 18),
        Gap = 10,
        AlignItems = AlignItems.Center,
        BackgroundColor = Color.Rgb(20, 48, 39),
        BorderWidth = new Edges { Top = 1 },
        BorderColor = Color.Rgb(38, 98, 76),
        Children =
        [
            Label("✓", 14, Green, 700),
            Label("Validation passed", 12, Color.Rgb(167, 236, 199), 650),
            Label("No schema or static-analysis errors found.", 11, Color.Rgb(124, 191, 157))
        ]
    };

    private Blob StatusBar() => new Row
    {
        Height = 27,
        Padding = new Edges(0, 12),
        Gap = 18,
        AlignItems = AlignItems.Center,
        BackgroundColor = Color.Rgb(36, 28, 36),
        Children =
        [
            Label("◉ main", 10, TextPrimary, 600),
            Label("0 errors", 10, Color.Rgb(213, 220, 231)),
            Label("1 warning", 10, Color.Rgb(213, 220, 231)),
            Spacer(),
            Label($"Ln 18, Col 26 · {editorZoom}%", 10, Color.Rgb(213, 220, 231)),
            Label("Spaces: 2", 10, Color.Rgb(213, 220, 231)),
            Label("UTF-8", 10, Color.Rgb(213, 220, 231)),
            Label("XQuery", 10, Color.Rgb(213, 220, 231)),
            Label("●", 9, Green)
        ]
    };

    private Blob DocumentTab(DocumentTab tab)
    {
        var active = ReferenceEquals(state.ActiveTab, tab);
        var color = tab.Document.Kind switch
        {
            DocumentKind.XQuery or DocumentKind.Xslt => Blue,
            DocumentKind.Xml => Amber,
            _ => Purple
        };
        return new Row
        {
            MinWidth = 150,
            Height = 40,
            Padding = new Edges(0, 13),
            Gap = 8,
            AlignItems = AlignItems.Center,
            BackgroundColor = active ? Background : Sidebar,
            BorderWidth = new Edges { Right = 1, Bottom = active ? 2 : 0 },
            BorderColor = active ? new Edges<Color> { Right = Border, Bottom = Accent } : new Edges<Color> { Right = Border },
            OnClick = (Action)(() =>
            {
                if (state.Tabs.Contains(tab))
                    state.ActiveTab = tab;
                hasResults = false;
                validationVisible = false;
                Rebuild();
            }),
            Children =
            [
                Label("◇", 12, color, 700),
                Label(tab.Title, 11, active ? TextPrimary : TextMuted, active ? 600 : 400),
                Spacer(),
                new Container
                {
                    Width = 24,
                    Height = 24,
                    AlignItems = AlignItems.Center,
                    JustifyContent = JustifyContent.Center,
                    BorderRadius = 5,
                    HoverStyle = new Style { BackgroundColor = Raised },
                    OnClick = (Action)(() => RequestClose(tab)),
                    Children = [Label("×", 14, TextMuted)]
                }
            ]
        };
    }

    private Blob FileRow(PlatformDocument document) => new Row
    {
        Height = 28,
        Padding = new Edges(0, 8 + 2 * 14),
        Gap = 8,
        AlignItems = AlignItems.Center,
        BackgroundColor = ReferenceEquals(state.ActiveDocument, document) ? Color.Rgb(37, 29, 32) : Colors.Transparent,
        BorderRadius = 5,
        OnClick = (Action)(() =>
        {
            state.ActiveDocument = document;
            hasResults = false;
            Rebuild();
        }),
        Children =
        [
            Label("◇", 12, document.Kind is DocumentKind.Xml ? Amber : Blue, 700),
            Label(document.DisplayName, 11, ReferenceEquals(state.ActiveDocument, document) ? TextPrimary : TextMuted,
                ReferenceEquals(state.ActiveDocument, document) ? 600 : 400)
        ]
    };

    private static Blob TreeRow(string icon, string label, int depth, bool expanded, Color? color = null) => new Row
    {
        Height = 28,
        Padding = new Edges(0, 8 + depth * 14),
        Gap = 7,
        AlignItems = AlignItems.Center,
        Children =
        [
            Label(icon, 12, color ?? TextFaint, expanded ? 500 : 700),
            Label(label, 11, color ?? TextMuted, expanded ? 600 : 400)
        ]
    };

    private Blob RailButton(string icon, string target) => new Container
    {
        Width = 38,
        Height = 38,
        AlignItems = AlignItems.Center,
        JustifyContent = JustifyContent.Center,
        BackgroundColor = activeSidebar == target ? Raised : Colors.Transparent,
        BorderRadius = 9,
        HoverStyle = new Style { BackgroundColor = Raised },
        OnClick = (Action)(() =>
        {
            activeSidebar = target;
            Rebuild();
        }),
        Children =
        [
            Label(icon, 17, activeSidebar == target ? TextPrimary : TextMuted, activeSidebar == target ? 650 : 400)
        ]
    };

    private Blob InspectorTab(string name) => new Container
    {
        Flex = 1,
        AlignItems = AlignItems.Center,
        JustifyContent = JustifyContent.Center,
        BackgroundColor = activePane == name ? Raised : Colors.Transparent,
        BorderRadius = 5,
        OnClick = (Action)(() => SetPane(name)),
        Children = [Label(name, 10, activePane == name ? TextPrimary : TextMuted, activePane == name ? 650 : 450)]
    };

    private static Blob CommandButton(string label, Func<Task> action) => new Button
    {
        Padding = new Edges(0, 11),
        Height = 32,
        BorderRadius = 6,
        BackgroundColor = Colors.Transparent,
        OnClick = action,
        HoverStyle = new Style { BackgroundColor = Raised },
        Children = [Label(label, 11, TextMuted, 550)]
    };

    private static Blob Menu(string label) => Label(label, 11, TextMuted);

    private static Blob BrandMark() => new Container
    {
        Width = 28,
        Height = 28,
        AlignItems = AlignItems.Center,
        JustifyContent = JustifyContent.Center,
        BackgroundColor = AccentSoft,
        BorderWidth = 1,
        BorderColor = Color.Rgb(113, 57, 44),
        BorderRadius = 8,
        Children = [Label("P", 14, Accent, 800)]
    };

    private Blob ZoomControls() => new Row
    {
        Height = 32,
        Gap = 1,
        AlignItems = AlignItems.Center,
        BackgroundColor = Surface,
        BorderWidth = 1,
        BorderColor = Border,
        BorderRadius = 7,
        Children =
        [
            ZoomButton("−", () => SetEditorZoom(editorZoom - 10)),
            new Container
            {
                Width = 48,
                AlignItems = AlignItems.Center,
                JustifyContent = JustifyContent.Center,
                OnClick = (Action)(() => SetEditorZoom(100)),
                Children = [Label($"{editorZoom}%", 10, TextMuted, 600)]
            },
            ZoomButton("+", () => SetEditorZoom(editorZoom + 10))
        ]
    };

    private static Blob ZoomButton(string label, Action action) => new Container
    {
        Width = 28,
        Height = 30,
        AlignItems = AlignItems.Center,
        JustifyContent = JustifyContent.Center,
        HoverStyle = new Style { BackgroundColor = Raised },
        OnClick = action,
        Children = [Label(label, 14, TextMuted, 600)]
    };

    private static Blob ToolbarIcon(string icon, string tooltip, Action? action = null) => new Container
    {
        Width = 34,
        Height = 34,
        AlignItems = AlignItems.Center,
        JustifyContent = JustifyContent.Center,
        BorderRadius = 7,
        OnClick = action ?? (() => { }),
        HoverStyle = new Style { BackgroundColor = Raised },
        Children = [Label(icon, 15, TextMuted)]
    };

    private static Blob Button(string label, Action action, Color background, Color foreground) => new Button
    {
        Padding = new Edges(0, 11),
        Height = 32,
        BorderRadius = 6,
        BackgroundColor = background,
        OnClick = action,
        HoverStyle = new Style { BackgroundColor = Raised },
        Children = [Label(label, 11, foreground, 550)]
    };

    private static Blob GhostButton(string label, Action action) => new Button
    {
        Height = 28,
        Padding = new Edges(0, 10),
        BorderRadius = 6,
        BackgroundColor = Raised,
        BorderWidth = 1,
        BorderColor = Border,
        HoverStyle = new Style { BackgroundColor = Color.Rgb(38, 46, 62) },
        OnClick = action,
        Children = [Label(label, 10, TextMuted, 600)]
    };

    private static Blob SearchField(string placeholder) => new Row
    {
        Height = 34,
        Padding = new Edges(0, 11),
        Gap = 7,
        AlignItems = AlignItems.Center,
        BackgroundColor = Background,
        BorderWidth = 1,
        BorderColor = Border,
        BorderRadius = 7,
        Children =
        [
            Label("⌕", 13, TextFaint),
            Label(placeholder, 11, TextFaint)
        ]
    };

    private static Blob ResultRow(string title, string path, string count) => new Column
    {
        Gap = 3,
        Padding = new Edges(8, 6),
        Children =
        [
            new Row
            {
                Children = [Label(title, 11, TextPrimary, 600), Spacer(), Label(count, 10, Accent, 600)]
            },
            Label(path, 9, TextFaint)
        ]
    };

    private static Blob OutlineRow(string title, int depth, string icon, Color color) => new Row
    {
        Height = 28,
        Padding = new Edges(0, 10 + depth * 14),
        Gap = 7,
        AlignItems = AlignItems.Center,
        Children =
        [
            Label(icon, 10, color, 700),
            Label(title, 10, TextMuted)
        ]
    };

    private static Blob OutlineCard(string title, string type, Color color) => new Row
    {
        Height = 34,
        Padding = new Edges(0, 9),
        Gap = 8,
        AlignItems = AlignItems.Center,
        BackgroundColor = Surface,
        BorderRadius = 6,
        Children =
        [
            Label("ƒ", 11, color, 700),
            Label(title, 10, TextPrimary, 550),
            Spacer(),
            Label(type, 8, TextFaint)
        ]
    };

    private static Blob ResultCard(string title, string value, Color color) => new Column
    {
        Width = 118,
        Height = 54,
        Padding = new Edges(8, 10),
        Gap = 4,
        BackgroundColor = Background,
        BorderWidth = 1,
        BorderColor = Border,
        BorderRadius = 7,
        Children =
        [
            Label(title.ToUpperInvariant(), 8, TextFaint, 750),
            Label(value, 15, color, 700)
        ]
    };

    private static Blob StatusCard(string title, string body, Color color) => new Column
    {
        Padding = 12,
        Gap = 6,
        BackgroundColor = Surface,
        BorderWidth = 1,
        BorderColor = Border,
        BorderRadius = 8,
        Children =
        [
            Label(title, 11, color, 650),
            Label(body, 10, TextFaint)
        ]
    };

    private static Blob PanelHeading(string label) => Label(label, 9, TextFaint, 750);

    private static Blob DetailRow(string label, string value) => new Row
    {
        Height = 28,
        Children = [Label(label, 10, TextMuted), Spacer(), Label(value, 10, TextPrimary, 600)]
    };

    private static readonly string[] Keywords =
    [
        "xquery", "version", "declare", "namespace", "function", "as", "element",
        "let", "for", "where", "order", "by", "return", "map", "option", "import",
        "descending", "ascending", "module", "variable", "external"
    ];

    private Blob ActiveEditor()
    {
        if (state.ActiveDocument is not PlatformDocument document)
            return new Container { Flex = 1 };

        var buffer = editors.TryGetValue(document, out var existing)
            ? existing
            : editors[document] = document switch
            {
                PhoenixTextDocument text => EditorBuffer.From(text, Rebuild),
                XmlDocument xml => EditorBuffer.FromReadOnly(xml.ToXmlString(), Rebuild),
                _ => EditorBuffer.FromReadOnly(string.Empty, Rebuild)
            };
        var fontSize = 13 * editorZoom / 100d;
        return new TextEditor(buffer.Controller)
        {
            Key = document.Id.ToString(),
            Flex = 1,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Edges(14, 8),
            BackgroundColor = Background,
            Color = TextPrimary,
            FontFamily = "monospace",
            FontSize = fontSize,
            LineHeight = 1.35,
            ShowLineNumbers = true,
            OverscanLines = 8,
            ReadOnly = document is not PhoenixTextDocument,
            Layers = [buffer.Syntax]
        };
    }

    private static IReadOnlyList<CodeEntry> QueryCode() =>
    [
        new(1, "xquery version \"3.1\";"),
        new(2, ""),
        new(3, "declare namespace catalog = \"urn:phoenixml:catalog\";"),
        new(4, ""),
        new(5, "declare function local:search(", 0, Purple),
        new(6, "  $term as xs:string,", 0, TextPrimary),
        new(7, "  $limit as xs:integer", 0, TextPrimary),
        new(8, ") as element(product)* {", 0, Purple),
        new(9, "  let $products := collection(\"catalog\")/catalog/product"),
        new(10, "  for $product in $products"),
        new(11, "  let $title := string($product/catalog:title)"),
        new(12, "  let $price := xs:decimal($product/catalog:price)"),
        new(13, "  where contains(lower-case($title), lower-case($term))"),
        new(14, "  order by $title"),
        new(15, "  return", 0, Amber),
        new(16, "    <product id=\"{$product/@id}\">"),
        new(17, "      <title>{$title}</title>"),
        new(18, "      <price>{$price}</price>", 0, Green, true),
        new(19, "    </product>"),
        new(20, "};"),
        new(21, ""),
        new(22, "local:search(\"field guide\", 24)")
    ];

    private static IReadOnlyList<CodeEntry> PriceCode() =>
    [
        new(1, "xquery version \"3.1\";"),
        new(2, ""),
        new(3, "declare option db:max-results \"50\";"),
        new(4, ""),
        new(5, "for $product in collection(\"catalog\")//product"),
        new(6, "let $price := xs:decimal($product/price)"),
        new(7, "where $price ge 25.00"),
        new(8, "order by $price descending"),
        new(9, "return", 0, Amber),
        new(10, "  map {"),
        new(11, "    \"sku\": string($product/@id),"),
        new(12, "    \"price\": $price"),
        new(13, "  }")
    ];

    private static IReadOnlyList<CodeEntry> SchemaCode() =>
    [
        new(1, "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"),
        new(2, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">"),
        new(3, "  <xs:element name=\"catalog\">"),
        new(4, "    <xs:complexType>"),
        new(5, "      <xs:sequence>"),
        new(6, "        <xs:element name=\"product\" maxOccurs=\"unbounded\">"),
        new(7, "          <xs:complexType>"),
        new(8, "            <xs:sequence>"),
        new(9, "              <xs:element name=\"title\" type=\"xs:string\"/>"),
        new(10, "              <xs:element name=\"price\" type=\"xs:decimal\"/>"),
        new(11, "            </xs:sequence>"),
        new(12, "            <xs:attribute name=\"id\" type=\"xs:ID\"/>"),
        new(13, "          </xs:complexType>"),
        new(14, "        </xs:element>"),
        new(15, "      </xs:sequence>"),
        new(16, "    </xs:complexType>"),
        new(17, "  </xs:element>"),
        new(18, "</xs:schema>")
    ];

    private static Blob Spacer() => new Container { Flex = 1 };

    private static Text Label(
        string content,
        double size,
        Color color,
        double weight = 400,
        string fontFamily = "sans-serif") => new()
    {
        Content = content,
        FontSize = size,
        FontWeight = weight,
        FontFamily = fontFamily,
        Color = color
    };

    private void SetNotice(string notice)
    {
        activePane = notice;
        activeSidebar = notice == "Rename" ? "Files" : activeSidebar;
        Rebuild();
    }

    private void SetPane(string pane)
    {
        activePane = pane;
        Rebuild();
    }

    private void SetEditorZoom(int zoom)
    {
        editorZoom = Math.Clamp(zoom, 70, 160);
        Rebuild();
    }

    private async Task OpenAsync()
    {
        await OpenFileCommand.ExecuteAsync(Dialogs(), state, settings, CancellationToken.None).ConfigureAwait(true);
    }

    private async Task SaveAsync()
    {
        await SaveFileCommand.ExecuteAsync(Dialogs(), state, settings, CancellationToken.None).ConfigureAwait(true);
    }

    private async Task SaveAsAsync()
    {
        await SaveAsFileCommand.ExecuteAsync(Dialogs(), state, settings, CancellationToken.None).ConfigureAwait(true);
    }

    private Blob CloseConfirmation()
    {
        if (pendingClose is null)
            return new Container();

        return new Portal
        {
            Width = Length.Percent(100),
            Height = Length.Percent(100),
            Scrim = Color.Rgba(0, 0, 0, 180),
            FocusScope = new FocusScopeOptions { Modal = true },
            OnDismiss = (Action<PopupDismissReason>)(_ =>
            {
                pendingClose = null;
                Rebuild();
            }),
            Children =
            [
                new Container
                {
                    Width = Length.Percent(100),
                    Height = Length.Percent(100),
                    AlignItems = AlignItems.Center,
                    JustifyContent = JustifyContent.Center,
                    Children =
                    [
                        new Column
                        {
                            Width = 430,
                            Padding = 22,
                            Gap = 16,
                            BackgroundColor = Surface,
                            BorderWidth = 1,
                            BorderColor = Border,
                            BorderRadius = 12,
                            Children =
                            [
                                Label("Save changes?", 18, TextPrimary, 700),
                                Label(
                                    $"Save changes to “{pendingClose.Title.TrimEnd('*')}” before closing?",
                                    12,
                                    TextMuted),
                                new Row
                                {
                                    Gap = 8,
                                    JustifyContent = JustifyContent.End,
                                    Children =
                                    [
                                        AsyncButton("Save and close", SaveAndCloseAsync),
                                        GhostButton("Don't save", DiscardAndClose),
                                        GhostButton("Cancel", CancelClose)
                                    ]
                                }
                            ]
                        }
                    ]
                }
            ]
        };
    }

    private static Blob AsyncButton(string label, Func<Task> action) => new Button
    {
        Height = 30,
        Padding = new Edges(0, 11),
        BorderRadius = 6,
        BackgroundColor = Accent,
        HoverStyle = new Style { BackgroundColor = Color.Rgb(255, 127, 91) },
        OnClick = action,
        Children = [Label(label, 10, Color.White, 650)]
    };

    private void RequestClose(DocumentTab tab)
    {
        if (tab.Document.IsDirty)
        {
            pendingClose = tab;
            Rebuild();
            return;
        }

        state.CloseTab(tab);
    }

    private async Task SaveAndCloseAsync()
    {
        var tab = pendingClose;
        if (tab is null)
            return;
        if (state.Tabs.Contains(tab))
            state.ActiveTab = tab;
        await SaveAsync().ConfigureAwait(true);
        if (!tab.Document.IsDirty && state.Tabs.Contains(tab))
        {
            pendingClose = null;
            state.CloseTab(tab);
        }
    }

    private void DiscardAndClose()
    {
        var tab = pendingClose;
        pendingClose = null;
        if (tab is not null && state.Tabs.Contains(tab))
            state.CloseTab(tab);
    }

    private void CancelClose()
    {
        pendingClose = null;
        Rebuild();
    }

    private GooFileDialog Dialogs() => new(() => window);

    private void OnTabAdded(object? sender, DocumentTab tab)
    {
        _ = tab;
        Rebuild();
    }

    private void OnTabClosed(object? sender, DocumentTab tab)
    {
        if (editors.Remove(tab.Document, out var editor))
            editor.Dispose();
        Rebuild();
    }

    private void OnActiveTabChanged(object? sender, DocumentTab? tab)
    {
        _ = tab;
        hasResults = false;
        validationVisible = false;
        Rebuild();
    }

    private void OnActiveDocumentChanged(object? sender, PlatformDocument? document)
    {
        _ = document;
        Rebuild();
    }

    private readonly record struct CodeEntry(
        int Number,
        string Code,
        int Indent = 0,
        Color? TokenColor = null,
        bool Selected = false);

    private sealed class EditorBuffer : IDisposable
    {
        public TextEditorController Controller { get; }
        public TextPresentationLayer Syntax { get; }
        public GooTextDocument Document { get; }
        private readonly PhoenixTextDocument? phoenixDocument;
        private readonly Action changed;

        private EditorBuffer(string text, PhoenixTextDocument? model, Action changed)
        {
            phoenixDocument = model;
            this.changed = changed;
            Document = new GooTextDocument(text);
            Controller = new TextEditorController(Document);
            Syntax = new TextPresentationLayer(Document);
            Document.Changed += OnDocumentChanged;
            RefreshSyntax();
        }

        public static EditorBuffer From(PhoenixTextDocument document, Action changed) =>
            new(document.Text, document, changed);

        public static EditorBuffer FromReadOnly(string text, Action changed) =>
            new(text, null, changed);

        private void OnDocumentChanged(TextDocumentChange change)
        {
            _ = change;
            if (phoenixDocument is not null)
                phoenixDocument.ReplaceAll(Document.GetText());
            RefreshSyntax();
            changed();
        }

        private void RefreshSyntax()
        {
            var text = Document.GetText();
            var styles = new List<TextStyleSpan>();
            var position = 0;
            while (position < text.Length)
            {
                var end = position + 1;
                Color? color = null;
                var weight = 400;
                var ch = text[position];

                if (ch is '"' or '\'')
                {
                    var quote = ch;
                    while (end < text.Length && text[end] != quote)
                        end++;
                    if (end < text.Length)
                        end++;
                    color = Green;
                }
                else if (ch == '<')
                {
                    var close = text.IndexOf('>', position);
                    end = close < 0 ? text.Length : close + 1;
                    color = Amber;
                }
                else if (ch == '$' || char.IsLetter(ch) || ch == '_' || char.IsDigit(ch))
                {
                    while (end < text.Length &&
                           (char.IsLetterOrDigit(text[end]) || text[end] is '_' or ':' or '-'))
                        end++;
                    var token = text[position..end];
                    if (token[0] == '$')
                        color = Blue;
                    else if (Keywords.Contains(token, StringComparer.Ordinal))
                    {
                        color = Purple;
                        weight = 600;
                    }
                    else if (token.StartsWith("xs:", StringComparison.Ordinal))
                        color = Amber;
                    else if (char.IsDigit(token[0]))
                        color = Color.Rgb(126, 198, 153);
                }

                if (color is not null)
                {
                    styles.Add(new TextStyleSpan(
                        $"syntax-{position}",
                        position,
                        end - position,
                        new Style { Color = color, FontWeight = weight }));
                }
                position = end;
            }

            Syntax.ReplaceStyles(styles);
        }

        public void Dispose()
        {
            Document.Changed -= OnDocumentChanged;
            Controller.Dispose();
            Syntax.Dispose();
        }
    }
}

internal static class Colors
{
    public static readonly Color Transparent = Color.Rgba(0, 0, 0, 0);
}

internal sealed class GooFileDialog(Func<Window?> windowProvider) : IFileDialog
{
    public Task<string?> OpenFileAsync(
        string title,
        IReadOnlyList<FileFilter> filters,
        CancellationToken ct) =>
        PickOneAsync(FileDialogKind.OpenFile, title, filters, null, ct);

    public Task<string?> OpenFolderAsync(string title, CancellationToken ct) =>
        PickOneAsync(FileDialogKind.Folder, title, [], null, ct);

    public Task<string?> SaveFileAsync(
        string title,
        string defaultExtension,
        IReadOnlyList<FileFilter> filters,
        CancellationToken ct) =>
        PickOneAsync(
            FileDialogKind.SaveFile,
            title,
            filters,
            string.IsNullOrEmpty(defaultExtension)
                ? null
                : $"document{(defaultExtension.StartsWith('.') ? defaultExtension : "." + defaultExtension)}",
            ct);

    private async Task<string?> PickOneAsync(
        FileDialogKind kind,
        string title,
        IReadOnlyList<FileFilter> filters,
        string? initialFileName,
        CancellationToken ct)
    {
        var owner = windowProvider()
            ?? throw new InvalidOperationException("A native file dialog requires an open window.");
        var options = new FileDialogOptions(
            title,
            initialFileName ?? string.Empty,
            false,
            filters.Select(ToNativeFilter).ToArray());
        var result = await owner.ShowFileDialogAsync(kind, options, ct).ConfigureAwait(true);
        return result.Status switch
        {
            FileDialogStatus.Success => result.Paths.Single(),
            FileDialogStatus.Cancelled => null,
            _ => throw new InvalidOperationException(
                $"The file dialog failed with {result.Status}: {result.Error}")
        };
    }

    private static Goo.FileDialogFilter ToNativeFilter(FileFilter filter) =>
        new(filter.Label, string.Join(
            ';',
            filter.Patterns.Select(pattern => pattern switch
            {
                "*" or "*.*" => "*",
                _ when pattern.StartsWith("*.", StringComparison.Ordinal) => pattern[2..],
                _ => pattern
            })));
}
