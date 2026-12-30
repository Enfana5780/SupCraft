using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using SupCraft.Media;

namespace SupCraft.Mac;

public sealed partial class MainWindow
{
    const int PreviewPageSize = 20;
    const string CustomLanguageCode = "__custom__";
    static readonly IBrush StageBrush = Brush.Parse("#0D131D");
    static readonly IBrush StageDeepBrush = Brush.Parse("#070B12");
    static readonly IBrush StagePlaceholderBrush = Brush.Parse("#8FA1BA");
    static readonly IBrush RowHoverBrush = new SolidColorBrush(Color.FromArgb(20, 65, 105, 239));

    Control workbenchWorkspace = null!, workbenchLog = null!;
    Control? previewPage, muxPage;
    readonly List<(string Key, Button Button)> pageTabs = [];
    readonly List<(string Key, Glyph Icon, TextBlock Label)> tabVisuals = [];
    string currentPage = "workbench";
    bool mediaClosed;
    const string RepositoryUrl = "https://github.com/Enfana5780/SupCraft";

    readonly (string Key, string Title, GlyphKind Icon)[] pageDefinitions =
    [
        ("workbench", "转换工作台", GlyphKind.Sliders),
        ("preview", "SUP 预览", GlyphKind.Eye),
        ("mux", "MKV 封装", GlyphKind.Package)
    ];

    Button githubButton = null!, themeButton = null!;
    Glyph githubIcon = null!, themeIcon = null!;

    Control BuildHeader()
    {
        var header = new Border { Height = 56, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(20, 0) };
        Appearance.Bind(header, Border.BackgroundProperty, "Header");
        Appearance.Bind(header, Border.BorderBrushProperty, "Line");
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 16 };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, VerticalAlignment = VerticalAlignment.Center };
        using (var icon = Assembly.GetExecutingAssembly().GetManifestResourceStream("SupCraft.Icon.png"))
            left.Children.Add(new Image { Source = new Bitmap(icon!), Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center });
        var brand = Appearance.Text("SupCraft", 19); brand.FontWeight = FontWeight.Bold;
        left.Children.Add(brand);
        left.Children.Add(MediaTabs());
        bar.Children.Add(left);

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        githubIcon = new Glyph(GlyphKind.GitHub, 16, "Ink2");
        githubButton = new Button { Content = githubIcon, Name = "github-button", Width = 34, Height = 34 };
        githubButton.Classes.Add("tool"); Appearance.SetVariant(githubButton, "icon");
        AutomationProperties.SetName(githubButton, "GitHub");
        ToolTip.SetTip(githubButton, "在系统浏览器中打开 SupCraft GitHub 仓库");
        githubButton.Click += async (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(RepositoryUrl) { UseShellExecute = true }); }
            catch { await ShowText("无法打开 GitHub", "未能启动系统浏览器，请手动访问：\n" + RepositoryUrl); }
        };
        tools.Children.Add(githubButton);

        themeIcon = new Glyph(GlyphKind.Moon, 16, "Ink2");
        themeButton = new Button { Content = themeIcon, Name = "theme-toggle", Width = 34, Height = 34 };
        themeButton.Classes.Add("tool"); Appearance.SetVariant(themeButton, "icon");
        themeButton.Click += (_, _) => Appearance.Apply(!Appearance.Dark);
        tools.Children.Add(themeButton);
        Grid.SetColumn(tools, 2); bar.Children.Add(tools);
        header.Child = bar;

        Appearance.Changed += UpdateThemeButton;
        UpdateThemeButton();
        return header;
    }

    void UpdateThemeButton()
    {
        if (themeButton == null || themeIcon == null) return;
        themeIcon.Kind = Appearance.Dark ? GlyphKind.Sun : GlyphKind.Moon;
        Appearance.Bind(themeIcon, Glyph.StrokeProperty, "Ink2");
        Appearance.Bind(githubIcon, Glyph.StrokeProperty, "Ink2");
        ToolTip.SetTip(themeButton, Appearance.Dark ? "切换到浅色模式" : "切换到深色模式");
    }

    Control MediaTabs()
    {
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        foreach (var (key, title, kind) in pageDefinitions)
        {
            var icon = new Glyph(kind, 16, "Muted");
            var label = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            Appearance.Bind(label, TextBlock.ForegroundProperty, "Muted");
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(icon); content.Children.Add(label);
            var button = new Button { Content = content, Name = "tab-" + key, VerticalAlignment = VerticalAlignment.Center };
            button.Classes.Add("tab");
            Appearance.SetVariant(button, "tab");
            button.Click += (_, _) => SwitchPage(key);
            button.PointerEntered += (_, _) => { if (key != currentPage) { Appearance.Bind(label, TextBlock.ForegroundProperty, "Ink"); Appearance.Bind(icon, Glyph.StrokeProperty, "Ink"); } };
            button.PointerExited += (_, _) => { if (key != currentPage) { Appearance.Bind(label, TextBlock.ForegroundProperty, "Muted"); Appearance.Bind(icon, Glyph.StrokeProperty, "Muted"); } };
            pageTabs.Add((key, button));
            tabVisuals.Add((key, icon, label));
            tabs.Children.Add(button);
        }
        return tabs;
    }

    void InitMediaPages(Grid body, Control workspace, Control logCard)
    {
        mediaBody = body;
        workbenchWorkspace = workspace;
        workbenchLog = logCard;
        UpdateTabStyles();
        Closing += (_, args) =>
        {
            if (muxRun != null)
            {
                args.Cancel = true;
                closeAfterMux = true;
                RequestMuxCancel();
            }
        };
        Closed += (_, _) =>
        {
            mediaClosed = true;
            DisposeMediaResources();
        };
    }

    Grid mediaBody = null!;

    void UpdateTabStyles()
    {
        foreach (var (key, button) in pageTabs)
        {
            bool active = key == currentPage;
            button.Classes.Set("active", active);
            Appearance.SetVariant(button, active ? "tab-active" : "tab");
        }
        foreach (var (key, icon, label) in tabVisuals)
        {
            Appearance.Bind(icon, Glyph.StrokeProperty, key == currentPage ? "AccentInk" : "Muted");
            Appearance.Bind(label, TextBlock.ForegroundProperty, key == currentPage ? "AccentInk" : "Muted");
        }
    }

    void SwitchPage(string key)
    {
        if (key != "workbench" && key != "preview" && key != "mux") return;
        currentPage = key;
        bool workbench = key == "workbench";
        workbenchWorkspace.IsVisible = workbench;
        workbenchLog.IsVisible = workbench;
        if (previewPage != null) previewPage.IsVisible = key == "preview";
        if (muxPage != null) muxPage.IsVisible = key == "mux";
        if (key == "preview")
        {
            EnsurePreviewPage();
            previewPage!.IsVisible = true;
            OnPreviewActivated();
        }
        else if (key == "mux")
        {
            EnsureMuxPage();
            muxPage!.IsVisible = true;
            OnMuxActivated();
        }
        UpdateTabStyles();
    }

    // Used by Program for --self-test-ui / --page; never submits overwrite or mux jobs.
    public void OpenMediaPage(string page, string? mediaDir = null)
    {
        if (page != "preview" && page != "mux") return;
        SwitchPage(page);
        if (string.IsNullOrWhiteSpace(mediaDir)) return;
        string dir = CleanDir(mediaDir);
        if (dir.Length == 0) return;
        if (page == "preview")
        {
            previewFollowDefault = false;
            _ = ScanPreviewDirectoryAsync(dir, null, true, true);
        }
        else SetMuxTestDirectory(dir);
    }

    void DisposeMediaResources()
    {
        previewListVersion++;
        previewDocVersion++;
        previewPageVersion++;
        previewLightToken++;
        previewOpenCts?.Cancel();
        previewPageCts?.Cancel();
        var session = previewSession;
        previewSession = null;
        if (session != null) DisposePreviewSession(session);
        ClosePreviewLightbox();
        ClearPreviewRows();
        muxScanVersion++;
        muxRun?.Cancel();
    }

    // ── Shared helpers ─────────────────────────────────────────
    static string CleanDir(string? path)
    {
        string value = (path ?? "").Trim().Trim('"');
        if (value.Length == 0) return "";
        try { value = Path.GetFullPath(value); } catch { }
        while (value.Length > 1 && (value[^1] == Path.DirectorySeparatorChar || value[^1] == Path.AltDirectorySeparatorChar)) value = value[..^1];
        return value;
    }

    static bool SamePath(string? left, string? right) => string.Equals(CleanDir(left), CleanDir(right), StringComparison.OrdinalIgnoreCase);

    static string JoinChild(string parent, string child)
    {
        string value = parent.Trim();
        while (value.Length > 1 && (value[^1] == '/' || value[^1] == '\\')) value = value[..^1];
        if (value.Length == 0) return child;
        if (value == "/" || value == "\\") return value + child;
        char separator = value.Contains('\\') && !value.Contains('/') ? '\\' : '/';
        return value + separator + child;
    }

    string DefaultOutputDirectory()
    {
        string configured = (output.Text ?? "").Trim();
        if (configured.Length > 0) return CleanDir(configured);
        if (jobs.Count > 0)
        {
            string? directory = Path.GetDirectoryName(jobs[0].Input);
            if (!string.IsNullOrWhiteSpace(directory)) return CleanDir(directory);
        }
        return "";
    }

    static Button SmallButton(string text, bool primary = false) => Appearance.NewButton(text, primary ? "small-primary" : "small");

    sealed class TextObserver(Action<string?> onChanged) : IObserver<string?>
    {
        public void OnNext(string? value) => onChanged(value);
        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }

    // TextBox.TextChanged is raised asynchronously; observe the property synchronously so
    // programmatic Text updates are still covered by the syncing guards.
    static void OnTextChangedNow(TextBox box, Action<string?> handler)
    {
        bool first = true;
        box.GetObservable(TextBox.TextProperty).Subscribe(new TextObserver(value =>
        {
            if (first) { first = false; return; }
            handler(value);
        }));
    }

    static string FormatTime(long milliseconds)
    {
        long total = Math.Max(0, milliseconds);
        long hours = total / 3_600_000;
        long minutes = total / 60_000 % 60;
        long seconds = total / 1000 % 60;
        long millis = total % 1000;
        return $"{hours:00}:{minutes:00}:{seconds:00}.{millis:000}";
    }

    static string FormatDuration(long milliseconds) => (Math.Max(0, milliseconds) / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " s";

    async Task<string?> PickFolderAsync(string title)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
            return folders.Count > 0 ? CleanDir(folders[0].TryGetLocalPath()) : null;
        }
        catch
        {
            return null;
        }
    }

    // ── SUP preview ────────────────────────────────────────────
    sealed class PreviewSession(string path, PgsDocument document, PgsCue[] cues)
    {
        public string Path { get; } = path;
        public PgsDocument Document { get; } = document;
        public PgsCue[] Cues { get; } = cues;
        public object Gate { get; } = new();
        public CancellationTokenSource Cancel { get; } = new();
    }

    sealed class PreviewRowUi
    {
        public required Border Root { get; init; }
        public required Image Image { get; init; }
        public required TextBlock Placeholder { get; init; }
        public bool Highlighted { get; init; }
    }

    TextBox previewDir = null!, previewSearch = null!, previewJump = null!;
    Button previewPickDir = null!, previewOpen = null!, previewRefresh = null!, previewUseOutput = null!, previewJumpButton = null!;
    Button previewFirst = null!, previewPrev = null!, previewNext = null!, previewLast = null!;
    ListBox previewList = null!;
    StackPanel previewRowsPanel = null!;
    ScrollViewer previewRowsScroll = null!;
    Control previewTableHeader = null!;
    TextBlock previewCount = null!, previewEmpty = null!, previewTitle = null!, previewStats = null!, previewPageInfo = null!, previewJumpError = null!, viewerOverlay = null!;
    readonly List<WriteableBitmap> previewRowBitmaps = [];
    string[] previewFiles = [];
    string previewSelectedPath = "";
    string previewListError = "";
    bool previewListLoading, previewFollowDefault = true, previewSyncingList, previewSyncingFields;
    int previewListVersion, previewDocVersion, previewPageVersion, previewPageIndex = 1, previewTotalPages = 1, previewLightToken;
    PreviewSession? previewSession;
    CancellationTokenSource? previewOpenCts, previewPageCts;
    Window? previewLightbox;

    void EnsurePreviewPage()
    {
        if (previewPage != null) return;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("300,*"), ColumnSpacing = 12 };

        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*"), RowSpacing = 8 };
        var leftHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        leftHead.Children.Add(SectionHeading("SUP 文件", ""));
        previewCount = Appearance.Text("未选择目录", 12, "Muted"); previewCount.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(previewCount, 1); leftHead.Children.Add(previewCount);
        left.Children.Add(leftHead);

        previewDir = new TextBox { PlaceholderText = "SUP 目录" };
        previewPickDir = SmallButton("选择目录");
        var dirRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        dirRow.Children.Add(previewDir); Grid.SetColumn(previewPickDir, 1); dirRow.Children.Add(previewPickDir);
        Grid.SetRow(dirRow, 1); left.Children.Add(dirRow);

        previewOpen = SmallButton("打开 SUP");
        previewRefresh = SmallButton("刷新");
        previewUseOutput = SmallButton("用输出目录");
        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("1.35*,0.9*,1.35*"), ColumnSpacing = 6 };
        foreach (var action in new[] { previewOpen, previewRefresh, previewUseOutput })
        {
            action.HorizontalAlignment = HorizontalAlignment.Stretch;
            action.VerticalAlignment = VerticalAlignment.Stretch;
        }
        actions.Children.Add(previewOpen);
        Grid.SetColumn(previewRefresh, 1); actions.Children.Add(previewRefresh);
        Grid.SetColumn(previewUseOutput, 2); actions.Children.Add(previewUseOutput);
        Grid.SetRow(actions, 2); left.Children.Add(actions);

        previewSearch = new TextBox { PlaceholderText = "搜索 SUP 文件名" };
        Grid.SetRow(previewSearch, 3); left.Children.Add(previewSearch);

        previewList = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0) };
        previewList.Styles.Add(new Style(s => s.OfType<ListBoxItem>()) { Setters = { new Setter(ListBoxItem.PaddingProperty, new Thickness(8, 6)), new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch) } });
        previewList.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((path, _) =>
        {
            var text = Appearance.Text(Path.GetFileName(path ?? ""), 12.5);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip(text, path ?? "");
            return text;
        });
        previewEmpty = new TextBlock { Text = "选择目录以查看 SUP 文件", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12) };
        Appearance.Bind(previewEmpty, TextBlock.ForegroundProperty, "Muted");
        var listArea = new Grid();
        listArea.Children.Add(previewList); listArea.Children.Add(previewEmpty);
        Grid.SetRow(listArea, 4); left.Children.Add(listArea);
        var leftCard = Card(left);
        grid.Children.Add(leftCard);

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 10 };
        var viewerHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        var titleStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        previewTitle = Appearance.Text("选择 SUP 文件", 16); previewTitle.FontWeight = FontWeight.SemiBold; previewTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        previewStats = Appearance.Text("", 12, "Muted"); previewStats.TextTrimming = TextTrimming.CharacterEllipsis;
        titleStack.Children.Add(previewTitle); titleStack.Children.Add(previewStats);
        viewerHead.Children.Add(titleStack);
        var jumpPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        jumpPanel.Children.Add(Appearance.Text("定位行", 12, "Muted"));
        previewJump = new TextBox { Width = 70, PlaceholderText = "行号" };
        jumpPanel.Children.Add(previewJump);
        previewJumpButton = SmallButton("跳转"); Appearance.SetVariant(previewJumpButton, "aux-small");
        jumpPanel.Children.Add(previewJumpButton);
        Grid.SetColumn(jumpPanel, 1); viewerHead.Children.Add(jumpPanel);
        right.Children.Add(viewerHead);

        previewTableHeader = BuildPreviewTableHeader();
        Grid.SetRow(previewTableHeader, 1); right.Children.Add(previewTableHeader);

        previewRowsPanel = new StackPanel { Spacing = 4 };
        previewRowsScroll = new ScrollViewer { Content = previewRowsPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsVisible = false };
        viewerOverlay = new TextBlock { Text = "从左侧选择 SUP 文件", FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24) };
        Appearance.Bind(viewerOverlay, TextBlock.ForegroundProperty, "Muted");
        var viewerArea = new Grid();
        viewerArea.Children.Add(previewRowsScroll); viewerArea.Children.Add(viewerOverlay);
        Grid.SetRow(viewerArea, 2); right.Children.Add(viewerArea);

        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        var pager = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        previewFirst = SmallButton("首页"); previewPrev = SmallButton("上一页");
        previewPageInfo = Appearance.Text("第 — / — 页", 12);
        previewNext = SmallButton("下一页"); previewLast = SmallButton("末页");
        pager.Children.Add(previewFirst); pager.Children.Add(previewPrev); pager.Children.Add(previewPageInfo); pager.Children.Add(previewNext); pager.Children.Add(previewLast);
        footer.Children.Add(pager);
        previewJumpError = Appearance.Text("", 11.5, "Danger"); previewJumpError.TextWrapping = TextWrapping.Wrap; previewJumpError.VerticalAlignment = VerticalAlignment.Center; previewJumpError.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(previewJumpError, 1); footer.Children.Add(previewJumpError);
        var pageHint = Appearance.Text("每页 20 条", 11.5, "Muted"); Grid.SetColumn(pageHint, 2); footer.Children.Add(pageHint);
        Grid.SetRow(footer, 3); right.Children.Add(footer);
        var rightCard = Card(right);
        Grid.SetColumn(rightCard, 1); grid.Children.Add(rightCard);

        previewPage = grid;
        Grid.SetRow(previewPage, 0); Grid.SetRowSpan(previewPage, 2); previewPage.IsVisible = false;
        mediaBody.Children.Add(previewPage);
        WirePreviewEvents();
        UpdatePreviewPager();
    }

    static Control BuildPreviewTableHeader()
    {
        var border = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(9, 0, 9, 6), IsVisible = false };
        Appearance.Bind(border, Border.BorderBrushProperty, "Line");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("36,200,64,*"), ColumnSpacing = 10 };
        var number = Appearance.Text("序号", 11.5, "Muted");
        var time = Appearance.Text("起止时间", 11.5, "Muted");
        var duration = Appearance.Text("时长", 11.5, "Muted");
        var bitmap = Appearance.Text("字幕位图", 11.5, "Muted");
        row.Children.Add(number);
        Grid.SetColumn(time, 1); row.Children.Add(time);
        Grid.SetColumn(duration, 2); row.Children.Add(duration);
        Grid.SetColumn(bitmap, 3); row.Children.Add(bitmap);
        border.Child = row;
        return border;
    }

    void WirePreviewEvents()
    {
        previewPickDir.Click += async (_, _) =>
        {
            string? dir = await PickFolderAsync("选择 SUP 目录");
            if (dir == null) return;
            previewFollowDefault = false;
            await ScanPreviewDirectoryAsync(dir, null, true, false);
        };
        previewOpen.Click += async (_, _) =>
        {
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "打开 SUP 文件", AllowMultiple = false, FileTypeFilter = [new FilePickerFileType("SUP 字幕") { Patterns = ["*.sup"] }] });
                string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
                if (string.IsNullOrWhiteSpace(path)) return;
                previewFollowDefault = false;
                await ScanPreviewDirectoryAsync(Path.GetDirectoryName(path) ?? "", path, false, true, true);
            }
            catch (Exception ex)
            {
                previewListError = "打开失败：" + ex.Message;
                RefreshPreviewListUi(null);
            }
        };
        previewRefresh.Click += async (_, _) => await ScanPreviewDirectoryAsync((previewDir.Text ?? "").Trim(), previewSelectedPath, true, true);
        previewUseOutput.Click += async (_, _) =>
        {
            previewFollowDefault = true;
            string dir = DefaultOutputDirectory();
            if (dir.Length == 0)
            {
                previewFiles = [];
                previewListVersion++;
                previewListLoading = false;
                previewListError = "";
                previewSyncingFields = true;
                previewDir.Text = "";
                previewSyncingFields = false;
                RefreshPreviewListUi(null);
                ResetPreviewViewer("选择 SUP 文件");
                return;
            }
            await ScanPreviewDirectoryAsync(dir, previewSelectedPath, true, false);
        };
        previewDir.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            previewFollowDefault = false;
            await ScanPreviewDirectoryAsync((previewDir.Text ?? "").Trim(), previewSelectedPath, true, false);
        };
        OnTextChangedNow(previewDir, _ => { if (!previewSyncingFields) previewFollowDefault = false; });
        OnTextChangedNow(previewSearch, _ => RefreshPreviewListUi(FindPreviewFile(previewSelectedPath)));
        previewList.SelectionChanged += async (_, _) =>
        {
            if (previewSyncingList) return;
            if (previewList.SelectedItem is string path) await OpenPreviewAsync(path, false);
        };
        OnTextChangedNow(previewJump, _ => previewJumpError.Text = "");
        previewJump.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            JumpPreview();
        };
        previewJumpButton.Click += (_, _) => JumpPreview();
        previewFirst.Click += async (_, _) => { if (previewSession != null) await LoadPreviewPageAsync(1, -1, false); };
        previewPrev.Click += async (_, _) => { if (previewSession != null) await LoadPreviewPageAsync(previewPageIndex - 1, -1, false); };
        previewNext.Click += async (_, _) => { if (previewSession != null) await LoadPreviewPageAsync(previewPageIndex + 1, -1, false); };
        previewLast.Click += async (_, _) => { if (previewSession != null) await LoadPreviewPageAsync(previewTotalPages, -1, false); };
    }

    void OnPreviewActivated()
    {
        if (!previewFollowDefault) return;
        string dir = DefaultOutputDirectory();
        string current = (previewDir.Text ?? "").Trim();
        if (dir.Length > 0 && !SamePath(dir, current)) _ = ScanPreviewDirectoryAsync(dir, previewSelectedPath, true, false);
    }

    string? FindPreviewFile(string? path) => string.IsNullOrEmpty(path) ? null : previewFiles.FirstOrDefault(file => SamePath(file, path));

    void RefreshPreviewListUi(string? target)
    {
        string filter = (previewSearch?.Text ?? "").Trim();
        string[] visible = previewListLoading || previewListError.Length > 0
            ? []
            : filter.Length == 0 ? previewFiles : previewFiles.Where(file => Path.GetFileName(file).Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
        string? selected = target == null ? null : visible.FirstOrDefault(file => SamePath(file, target));
        previewSyncingList = true;
        previewList.ItemsSource = visible;
        previewList.SelectedItem = selected;
        previewSyncingList = false;

        string dir = (previewDir?.Text ?? "").Trim();
        if (previewListLoading) previewCount.Text = "读取中…";
        else if (previewListError.Length > 0) previewCount.Text = "读取失败";
        else if (dir.Length == 0) previewCount.Text = "未选择目录";
        else previewCount.Text = filter.Length > 0 ? $"{visible.Length} / {previewFiles.Length} 个文件" : $"{previewFiles.Length} 个文件";

        string message;
        if (previewListLoading) message = "正在读取 SUP 文件…";
        else if (previewListError.Length > 0) message = previewListError;
        else if (dir.Length == 0) message = "选择目录以查看 SUP 文件";
        else if (previewFiles.Length == 0) message = "未找到 SUP 文件";
        else if (visible.Length == 0) message = "没有匹配的 SUP 文件";
        else message = "";
        previewEmpty.Text = message;
        Appearance.Bind(previewEmpty, TextBlock.ForegroundProperty, previewListError.Length > 0 && !previewListLoading ? "Danger" : "Muted");
        previewEmpty.IsVisible = message.Length > 0;
    }

    async Task ScanPreviewDirectoryAsync(string rawDir, string? wantedPath, bool selectFirst, bool reloadSelected, bool openWantedEvenIfMissing = false)
    {
        string dir = CleanDir(rawDir);
        int version = ++previewListVersion;
        if ((previewDir.Text ?? "") != dir)
        {
            previewSyncingFields = true;
            previewDir.Text = dir;
            previewSyncingFields = false;
        }
        previewFiles = [];
        previewListError = "";
        previewListLoading = false;
        if (dir.Length == 0)
        {
            RefreshPreviewListUi(null);
            ResetPreviewViewer("选择 SUP 文件");
            return;
        }
        previewListLoading = true;
        RefreshPreviewListUi(null);
        string[] files;
        try
        {
            files = await Task.Run(() =>
            {
                if (!Directory.Exists(dir)) throw new DirectoryNotFoundException("目录不存在：" + dir);
                return DesktopMux.Scan(dir, ".sup") ?? [];
            });
        }
        catch (Exception ex)
        {
            if (version != previewListVersion) return;
            previewListLoading = false;
            previewListError = ex is DirectoryNotFoundException ? ex.Message : "扫描失败：" + ex.Message;
            previewFiles = [];
            RefreshPreviewListUi(null);
            ResetPreviewViewer(previewListError, true);
            return;
        }
        if (version != previewListVersion) return;
        previewListLoading = false;
        previewFiles = files;
        string? target = null;
        if (!string.IsNullOrWhiteSpace(wantedPath))
        {
            target = previewFiles.FirstOrDefault(file => SamePath(file, wantedPath));
            if (target == null && openWantedEvenIfMissing) target = CleanDirFilePath(wantedPath);
        }
        if (target == null && selectFirst && previewFiles.Length > 0) target = previewFiles[0];
        RefreshPreviewListUi(target);
        if (target == null)
        {
            ResetPreviewViewer("选择 SUP 文件");
            return;
        }
        await OpenPreviewAsync(target, reloadSelected);
    }

    static string CleanDirFilePath(string path)
    {
        string value = (path ?? "").Trim().Trim('"');
        try { return Path.GetFullPath(value); } catch { return value; }
    }

    void ResetPreviewViewer(string message, bool error = false)
    {
        ReleasePreviewDocument();
        previewSelectedPath = "";
        previewPageIndex = 1; previewTotalPages = 1;
        previewTitle.Text = "选择 SUP 文件";
        previewStats.Text = "";
        previewPageInfo.Text = "第 — / — 页";
        previewJumpError.Text = "";
        UpdatePreviewPager();
        SetPreviewViewerMessage(message, error);
    }

    void SetPreviewViewerMessage(string message, bool error = false)
    {
        previewTableHeader.IsVisible = false;
        previewRowsScroll.IsVisible = false;
        viewerOverlay.IsVisible = true;
        viewerOverlay.Text = message;
        Appearance.Bind(viewerOverlay, TextBlock.ForegroundProperty, error ? "Danger" : "Muted");
    }

    void ReleasePreviewDocument()
    {
        ClosePreviewLightbox();
        previewDocVersion++;
        previewOpenCts?.Cancel();
        var session = previewSession;
        previewSession = null;
        if (session != null) DisposePreviewSession(session);
        ClearPreviewRows();
    }

    static void DisposePreviewSession(PreviewSession session)
    {
        try { session.Cancel.Cancel(); } catch { }
        _ = Task.Run(() =>
        {
            lock (session.Gate)
            {
                try { session.Document.Dispose(); } catch { }
            }
            try { session.Cancel.Dispose(); } catch { }
        });
    }

    void ClearPreviewRows()
    {
        previewPageVersion++;
        previewPageCts?.Cancel();
        previewPageCts?.Dispose();
        previewPageCts = null;
        previewRowsPanel?.Children.Clear();
        foreach (var bitmap in previewRowBitmaps) { try { bitmap.Dispose(); } catch { } }
        previewRowBitmaps.Clear();
    }

    async Task OpenPreviewAsync(string path, bool force)
    {
        path = CleanDirFilePath(path);
        if (path.Length == 0) return;
        if (!force && previewSession != null && SamePath(previewSession.Path, path)) return;
        previewSelectedPath = path;
        ReleasePreviewDocument();
        int version = previewDocVersion;
        var openCts = new CancellationTokenSource();
        previewOpenCts = openCts;
        var token = openCts.Token;
        previewPageIndex = 1; previewTotalPages = 1;
        previewTitle.Text = Path.GetFileName(path);
        ToolTip.SetTip(previewTitle, path);
        previewStats.Text = "";
        previewPageInfo.Text = "第 — / — 页";
        previewJumpError.Text = "";
        UpdatePreviewPager();
        SetPreviewViewerMessage("正在读取 SUP…");
        try
        {
            var opened = await Task.Run(() =>
            {
                var document = PgsDocument.Open(path, token);
                try
                {
                    token.ThrowIfCancellationRequested();
                    int count = document.Count;
                    var cues = new PgsCue[count];
                    for (int i = 0; i < count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        cues[i] = document.GetCue(i);
                    }
                    return (Document: document, Cues: cues);
                }
                catch
                {
                    document.Dispose();
                    throw;
                }
            }, token);
            if (version != previewDocVersion || token.IsCancellationRequested || mediaClosed)
            {
                try { opened.Document.Dispose(); } catch { }
                return;
            }
            var session = new PreviewSession(path, opened.Document, opened.Cues);
            previewSession = session;
            previewStats.Text = $"{session.Document.Width} × {session.Document.Height} · 共 {session.Cues.Length} 条";
            if (session.Cues.Length == 0)
            {
                previewPageInfo.Text = "第 0 / 0 页";
                UpdatePreviewPager();
                SetPreviewViewerMessage("此 SUP 不含字幕画面");
                return;
            }
            await LoadPreviewPageAsync(1, -1, false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (version != previewDocVersion) return;
            previewStats.Text = "";
            SetPreviewViewerMessage("无法打开 SUP：" + ex.Message, true);
        }
    }

    void UpdatePreviewPager()
    {
        bool has = previewSession != null && previewSession.Cues.Length > 0;
        previewFirst.IsEnabled = previewPrev.IsEnabled = has && previewPageIndex > 1;
        previewNext.IsEnabled = previewLast.IsEnabled = has && previewPageIndex < previewTotalPages;
    }

    async Task LoadPreviewPageAsync(int page, int highlight, bool bringIntoView)
    {
        var session = previewSession;
        if (session == null) return;
        int docVersion = previewDocVersion;
        int total = Math.Max(1, (int)Math.Ceiling(session.Cues.Length / (double)PreviewPageSize));
        page = Math.Clamp(page, 1, total);
        ClearPreviewRows();
        previewPageIndex = page;
        previewTotalPages = total;
        previewPageInfo.Text = $"第 {page} / {total} 页";
        UpdatePreviewPager();
        var pageCts = CancellationTokenSource.CreateLinkedTokenSource(session.Cancel.Token);
        previewPageCts = pageCts;
        int pageVersion = previewPageVersion;
        var token = pageCts.Token;
        int start = (page - 1) * PreviewPageSize;
        int end = Math.Min(session.Cues.Length, start + PreviewPageSize);
        var rows = new List<PreviewRowUi>(end - start);
        for (int i = start; i < end; i++)
        {
            var row = CreatePreviewRow(session.Cues[i], i, i == highlight);
            rows.Add(row);
            previewRowsPanel.Children.Add(row.Root);
        }
        previewTableHeader.IsVisible = true;
        viewerOverlay.IsVisible = false;
        previewRowsScroll.IsVisible = true;
        if (bringIntoView && highlight >= start && highlight < end)
        {
            var target = rows[highlight - start].Root;
            Dispatcher.UIThread.Post(() => { if (docVersion == previewDocVersion && pageVersion == previewPageVersion) target.BringIntoView(); }, DispatcherPriority.Background);
        }
        _ = RenderPreviewPageAsync(session, docVersion, pageVersion, start, rows, token);
        await Task.CompletedTask;
    }

    PreviewRowUi CreatePreviewRow(PgsCue cue, int index, bool highlighted)
    {
        var root = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6), BorderThickness = new Thickness(1), Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("36,200,64,*"), ColumnSpacing = 10 };
        var number = Appearance.Text((index + 1).ToString(CultureInfo.InvariantCulture), 12, "Muted"); number.FontWeight = FontWeight.SemiBold;
        grid.Children.Add(number);

        var timePanel = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var time = Appearance.Text($"{FormatTime(cue.StartMs)} – {FormatTime(cue.EndMs)}", 11.5); time.FontFamily = new FontFamily("Menlo,Consolas,monospace");
        timePanel.Children.Add(time);
        if (cue.Forced)
        {
            var forced = Appearance.Text("强制", 10.5, "Accent"); forced.FontWeight = FontWeight.SemiBold;
            timePanel.Children.Add(forced);
        }
        Grid.SetColumn(timePanel, 1); grid.Children.Add(timePanel);

        var duration = Appearance.Text(FormatDuration(cue.EndMs - cue.StartMs), 11.5, "Muted"); duration.FontFamily = new FontFamily("Menlo,Consolas,monospace"); duration.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(duration, 2); grid.Children.Add(duration);

        var cell = new Border { Background = StageBrush, CornerRadius = new CornerRadius(6), Height = 60, Padding = new Thickness(10, 6), ClipToBounds = true };
        var layer = new Grid();
        var image = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, IsVisible = false };
        var placeholder = new TextBlock { Text = "加载中…", FontSize = 11, Foreground = StagePlaceholderBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        layer.Children.Add(image); layer.Children.Add(placeholder);
        cell.Child = layer; Grid.SetColumn(cell, 3); grid.Children.Add(cell);
        root.Child = grid;

        var ui = new PreviewRowUi { Root = root, Image = image, Placeholder = placeholder, Highlighted = highlighted };
        if (highlighted)
        {
            Appearance.Bind(root, Border.BorderBrushProperty, "Accent");
            Appearance.Bind(root, Border.BackgroundProperty, "AccentSoft");
        }
        root.PointerEntered += (_, _) => { if (!ui.Highlighted) root.Background = RowHoverBrush; };
        root.PointerExited += (_, _) => { if (!ui.Highlighted) root.Background = Brushes.Transparent; };
        root.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(root).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            _ = OpenPreviewLightbox(index);
        };
        return ui;
    }

    static (int Width, int Height, byte[]? Pixels) RenderPreviewCue(PreviewSession session, int index, CancellationToken token)
    {
        lock (session.Gate)
        {
            token.ThrowIfCancellationRequested();
            var image = session.Document.Render(index, token);
            token.ThrowIfCancellationRequested();
            if (image.Width <= 0 || image.Height <= 0 || image.Bgra == null || image.Bgra.Length == 0) return (0, 0, null);
            return (image.Width, image.Height, PremultiplyBgra(image.Bgra, image.Width, image.Height));
        }
    }

    static byte[] PremultiplyBgra(byte[] source, int width, int height)
    {
        int count = checked(width * height * 4);
        var pixels = new byte[count];
        int available = Math.Min(count, source.Length);
        for (int i = 0; i + 3 < available; i += 4)
        {
            int alpha = source[i + 3];
            if (alpha == 0) continue;
            if (alpha == 255)
            {
                pixels[i] = source[i]; pixels[i + 1] = source[i + 1]; pixels[i + 2] = source[i + 2]; pixels[i + 3] = 255;
            }
            else
            {
                pixels[i] = (byte)((source[i] * alpha + 127) / 255);
                pixels[i + 1] = (byte)((source[i + 1] * alpha + 127) / 255);
                pixels[i + 2] = (byte)((source[i + 2] * alpha + 127) / 255);
                pixels[i + 3] = (byte)alpha;
            }
        }
        return pixels;
    }

    static WriteableBitmap? CreateBitmap(int width, int height, byte[] pixels)
    {
        if (width <= 0 || height <= 0) return null;
        try
        {
            var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var buffer = bitmap.Lock())
            {
                int rowBytes = width * 4;
                if (buffer.RowBytes == rowBytes)
                {
                    Marshal.Copy(pixels, 0, buffer.Address, Math.Min(pixels.Length, rowBytes * height));
                }
                else
                {
                    int copy = Math.Min(rowBytes, pixels.Length);
                    for (int y = 0; y < height && y * rowBytes < pixels.Length; y++)
                        Marshal.Copy(pixels, y * rowBytes, IntPtr.Add(buffer.Address, y * buffer.RowBytes), Math.Min(copy, pixels.Length - y * rowBytes));
                }
            }
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    async Task RenderPreviewPageAsync(PreviewSession session, int docVersion, int pageVersion, int start, List<PreviewRowUi> rows, CancellationToken token)
    {
        try
        {
            for (int offset = 0; offset < rows.Count; offset++)
            {
                token.ThrowIfCancellationRequested();
                if (docVersion != previewDocVersion || pageVersion != previewPageVersion) return;
                int index = start + offset;
                var row = rows[offset];
                try
                {
                    var result = await Task.Run(() => RenderPreviewCue(session, index, token), token);
                    if (token.IsCancellationRequested || docVersion != previewDocVersion || pageVersion != previewPageVersion) return;
                    if (result.Pixels == null)
                    {
                        row.Placeholder.Text = "无画面";
                        row.Placeholder.IsVisible = true;
                        row.Image.IsVisible = false;
                        continue;
                    }
                    var bitmap = CreateBitmap(result.Width, result.Height, result.Pixels);
                    if (bitmap == null)
                    {
                        row.Placeholder.Text = "无画面";
                        continue;
                    }
                    if (token.IsCancellationRequested || docVersion != previewDocVersion || pageVersion != previewPageVersion)
                    {
                        bitmap.Dispose();
                        return;
                    }
                    previewRowBitmaps.Add(bitmap);
                    row.Image.Source = bitmap;
                    row.Image.IsVisible = true;
                    row.Placeholder.IsVisible = false;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch
                {
                    if (docVersion != previewDocVersion || pageVersion != previewPageVersion) return;
                    row.Placeholder.Text = "无法显示";
                    row.Placeholder.IsVisible = true;
                    row.Image.IsVisible = false;
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    void JumpPreview()
    {
        var session = previewSession;
        if (session == null || session.Cues.Length == 0)
        {
            previewJumpError.Text = "请先打开 SUP 文件。";
            return;
        }
        string text = (previewJump.Text ?? "").Trim();
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int line) || line < 1 || line > session.Cues.Length)
        {
            previewJumpError.Text = $"请输入 1–{session.Cues.Length} 之间的行号。";
            return;
        }
        previewJumpError.Text = "";
        int page = (line - 1) / PreviewPageSize + 1;
        _ = LoadPreviewPageAsync(page, line - 1, true);
    }

    void ClosePreviewLightbox()
    {
        previewLightToken++;
        var box = previewLightbox;
        previewLightbox = null;
        if (box == null) return;
        try { box.Close(); } catch { }
    }

    async Task OpenPreviewLightbox(int index)
    {
        var session = previewSession;
        if (session == null || index < 0 || index >= session.Cues.Length) return;
        ClosePreviewLightbox();
        int docVersion = previewDocVersion;
        int lightVersion = ++previewLightToken;
        int localSeq = 0, currentIndex = index;
        WriteableBitmap? bitmap = null;
        CancellationTokenSource? renderCts = null;
        bool closed = false;

        var box = new Window { Width = 1040, Height = 680, MinWidth = 560, MinHeight = 380, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = StageBrush, ShowInTaskbar = false };
        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(14), RowSpacing = 12 };
        var image = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Margin = new Thickness(10), IsVisible = false };
        var placeholder = new TextBlock { Text = "正在渲染…", FontSize = 13, Foreground = StagePlaceholderBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(24) };
        var layer = new Grid();
        layer.Children.Add(image); layer.Children.Add(placeholder);
        var stage = new Border { Background = StageDeepBrush, CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = layer };
        root.Children.Add(stage);
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        Grid.SetRow(footer, 1); root.Children.Add(footer);
        var caption = new TextBlock { FontSize = 12.5, Foreground = Brush.Parse("#D5DEED"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        footer.Children.Add(caption);
        Button DarkButton(string text)
        {
            var button = Appearance.NewButton(text, "stage");
            button.MinHeight = 34; button.Padding = new Thickness(12, 0);
            return button;
        }
        var prev = DarkButton("上一条"); var next = DarkButton("下一条"); var close = DarkButton("关闭");
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        nav.Children.Add(prev); nav.Children.Add(next); nav.Children.Add(close);
        Grid.SetColumn(nav, 1); footer.Children.Add(nav);

        async Task ShowAsync(int idx)
        {
            if (closed || idx < 0 || idx >= session.Cues.Length) return;
            int seq = ++localSeq;
            renderCts?.Cancel();
            renderCts?.Dispose();
            renderCts = CancellationTokenSource.CreateLinkedTokenSource(session.Cancel.Token);
            var token = renderCts.Token;
            currentIndex = idx;
            var cue = session.Cues[idx];
            box.Title = $"{Path.GetFileName(session.Path)} · 第 {idx + 1} 条";
            caption.Text = $"第 {idx + 1} 条 · {FormatTime(cue.StartMs)} – {FormatTime(cue.EndMs)} · 时长 {FormatDuration(cue.EndMs - cue.StartMs)}{(cue.Forced ? " · 强制" : "")}";
            prev.IsEnabled = idx > 0;
            next.IsEnabled = idx + 1 < session.Cues.Length;
            image.IsVisible = false;
            image.Source = null;
            bitmap?.Dispose();
            bitmap = null;
            placeholder.Text = "正在渲染…";
            placeholder.IsVisible = true;
            try
            {
                var result = await Task.Run(() => RenderPreviewCue(session, idx, token), token);
                if (closed || seq != localSeq || lightVersion != previewLightToken || docVersion != previewDocVersion || previewSession != session || token.IsCancellationRequested) return;
                if (result.Pixels == null)
                {
                    placeholder.Text = "此条没有可见画面";
                    return;
                }
                var bmp = CreateBitmap(result.Width, result.Height, result.Pixels);
                if (bmp == null)
                {
                    placeholder.Text = "此条没有可见画面";
                    return;
                }
                if (closed || seq != localSeq || lightVersion != previewLightToken || docVersion != previewDocVersion || previewSession != session || token.IsCancellationRequested)
                {
                    bmp.Dispose();
                    return;
                }
                bitmap = bmp;
                image.Source = bitmap;
                image.IsVisible = true;
                placeholder.IsVisible = false;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!closed && seq == localSeq) { placeholder.Text = "无法渲染：" + ex.Message; placeholder.IsVisible = true; }
            }
        }

        prev.Click += async (_, _) => { if (currentIndex > 0) await ShowAsync(currentIndex - 1); };
        next.Click += async (_, _) => { if (currentIndex + 1 < session.Cues.Length) await ShowAsync(currentIndex + 1); };
        close.Click += (_, _) => box.Close();
        box.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Escape) { box.Close(); e.Handled = true; }
            else if (e.Key == Key.Left && currentIndex > 0) { e.Handled = true; await ShowAsync(currentIndex - 1); }
            else if (e.Key == Key.Right && currentIndex + 1 < session.Cues.Length) { e.Handled = true; await ShowAsync(currentIndex + 1); }
        };
        box.Closed += (_, _) =>
        {
            closed = true;
            localSeq++;
            renderCts?.Cancel();
            renderCts?.Dispose();
            renderCts = null;
            image.Source = null;
            bitmap?.Dispose();
            bitmap = null;
            if (previewLightbox == box) previewLightbox = null;
        };
        box.Opened += (_, _) => { box.Focus(); _ = ShowAsync(index); };
        box.Content = root;
        previewLightbox = box;
        try { await box.ShowDialog(this); }
        catch { if (previewLightbox == box) previewLightbox = null; }
    }

    // ── MKV mux ────────────────────────────────────────────────
    sealed class LanguageItem(string code, string label)
    {
        public string Code { get; } = code;
        public string Label { get; } = label;
        public override string ToString() => Label;
    }

    sealed class SubChoice(string path, string label)
    {
        public string Path { get; } = path;
        public string Label { get; } = label;
        public override string ToString() => Label;
    }

    sealed class MuxRowUi
    {
        public required CheckBox Check { get; init; }
        public required ComboBox Combo { get; init; }
        public required TextBlock Status { get; init; }
        public required TextBlock Error { get; init; }
    }

    sealed class MuxRowState
    {
        public required string Video { get; init; }
        public required string MatchKind { get; init; }
        public required string OriginalSubtitle { get; init; }
        public string Subtitle { get; set; } = "";
        public bool Checked { get; set; }
        public MuxRowUi Ui { get; set; } = null!;
        public Control UiRoot { get; set; } = null!;
    }

    TextBox muxVideoDir = null!, muxSupDir = null!, muxOutDir = null!, muxLanguageCustom = null!, muxTool = null!;
    Button muxPickVideo = null!, muxPickSup = null!, muxPickOut = null!, muxPickTool = null!, muxScanButton = null!, muxSubmitButton = null!, muxCancelButton = null!;
    ComboBox muxLanguageCombo = null!;
    CheckBox muxOverwrite = null!, muxSelectAll = null!;
    TextBlock muxOutHint = null!, muxOverwriteWarn = null!, muxToolHint = null!, muxSummary = null!, muxBulkCount = null!, muxTableEmpty = null!, muxRunStatus = null!, muxRunDetail = null!, muxError = null!;
    ProgressBar muxProgress = null!;
    StackPanel muxRowsPanel = null!;
    ScrollViewer muxRowsScroll = null!;
    Control muxBulkBar = null!, muxTableHeader = null!, muxToolField = null!;
    readonly List<LanguageItem> muxLanguageItems = [];
    List<MuxRowState> muxRows = [];
    string[] muxSubtitles = [];
    bool muxInitialized, muxVideoTouched, muxSupTouched, muxOutTouched, muxSyncingFields, muxSyncingRows, muxScanning, muxRunning, muxPreparing, closeAfterMux;
    string muxLastAutoKey = "";
    int muxScanVersion, muxRunVersion;
    CancellationTokenSource? muxRun;

    void EnsureMuxPage()
    {
        if (muxPage != null) return;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("360,*"), ColumnSpacing = 12 };

        // Left: settings
        muxVideoDir = new TextBox { PlaceholderText = "选择 MKV 视频目录" };
        muxPickVideo = SmallButton("选择目录"); muxPickVideo.Width = 88;
        muxSupDir = new TextBox { PlaceholderText = "默认使用工作台输出目录" };
        muxPickSup = SmallButton("选择目录"); muxPickSup.Width = 88;
        muxOutDir = new TextBox { PlaceholderText = "默认与视频目录相同" };
        muxPickOut = SmallButton("选择目录"); muxPickOut.Width = 88;
        muxTool = new TextBox { PlaceholderText = "选择 mkvmerge 或 mkvmerge.exe" };
        muxPickTool = SmallButton("选择文件"); muxPickTool.Width = 88;

        muxOutHint = Appearance.Text("", 11, "Accent"); muxOutHint.TextWrapping = TextWrapping.Wrap; muxOutHint.FontFamily = new FontFamily("Menlo,Consolas,monospace");
        muxOverwriteWarn = Appearance.Text("覆盖后，原文件无法恢复。", 12, "Danger"); muxOverwriteWarn.IsVisible = false;
        muxToolHint = Appearance.Text("", 11, "Danger"); muxToolHint.TextWrapping = TextWrapping.Wrap; muxToolHint.IsVisible = false;

        muxLanguageCombo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MaxDropDownHeight = 260,
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<LanguageItem>((item, _) =>
            {
                var text = Appearance.Text(item?.Label ?? "", 13); text.TextTrimming = TextTrimming.CharacterEllipsis; text.TextWrapping = TextWrapping.NoWrap; return text;
            })
        };
        var languageCodes = (DesktopMux.LanguageCodes ?? []).Where(code => !string.IsNullOrWhiteSpace(code)).ToList();
        if (!languageCodes.Any(code => string.Equals(code, "zh-Hans", StringComparison.OrdinalIgnoreCase))) languageCodes.Insert(0, "zh-Hans");
        foreach (string code in languageCodes)
        {
            string name = DesktopMux.LanguageName(code);
            muxLanguageItems.Add(new LanguageItem(code, string.IsNullOrWhiteSpace(name) ? code : $"{name}（{code}）"));
        }
        muxLanguageItems.Add(new LanguageItem(CustomLanguageCode, "其他语言代码…"));
        muxLanguageCombo.ItemsSource = muxLanguageItems;
        int defaultLanguage = muxLanguageItems.FindIndex(item => string.Equals(item.Code, "zh-Hans", StringComparison.OrdinalIgnoreCase));
        muxLanguageCombo.SelectedIndex = defaultLanguage >= 0 ? defaultLanguage : 0;
        muxLanguageCustom = new TextBox { PlaceholderText = "如 nl、pt-BR", MaxLength = 35, IsVisible = false };

        muxOverwrite = new CheckBox { Content = "覆盖源视频" };

        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Field("视频目录", PathField(muxVideoDir, muxPickVideo)));
        panel.Children.Add(Field("SUP 字幕目录", PathField(muxSupDir, muxPickSup)));
        var languageStack = new StackPanel { Spacing = 6 };
        languageStack.Children.Add(muxLanguageCombo); languageStack.Children.Add(muxLanguageCustom);
        panel.Children.Add(Field("字幕轨语言", languageStack));
        var outStack = new StackPanel { Spacing = 6 };
        outStack.Children.Add(PathField(muxOutDir, muxPickOut)); outStack.Children.Add(muxOutHint);
        panel.Children.Add(Field("输出父目录", outStack));
        var overwriteStack = new StackPanel { Spacing = 5 };
        overwriteStack.Children.Add(muxOverwrite); overwriteStack.Children.Add(muxOverwriteWarn);
        panel.Children.Add(overwriteStack);
        var toolStack = new StackPanel { Spacing = 6 };
        toolStack.Children.Add(PathField(muxTool, muxPickTool)); toolStack.Children.Add(muxToolHint);
        muxToolField = Field("mkvmerge 路径", toolStack);
        muxToolField.IsVisible = false;
        panel.Children.Add(muxToolField);
        muxScanButton = Appearance.NewButton("扫描", "primary");
        muxScanButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        panel.Children.Add(muxScanButton);

        var leftGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 12 };
        leftGrid.Children.Add(SectionHeading("封装设置", ""));
        var leftScroll = new ScrollViewer { Content = new Border { Padding = new Thickness(0, 0, 6, 0), Child = panel }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(leftScroll, 1); leftGrid.Children.Add(leftScroll);
        grid.Children.Add(Card(leftGrid));

        // Right: pairs and actions
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"), RowSpacing = 10 };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        head.Children.Add(SectionHeading("配对清单", ""));
        muxSummary = Appearance.Text("尚未扫描", 12, "Muted"); muxSummary.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(muxSummary, 1); head.Children.Add(muxSummary);
        right.Children.Add(head);

        var bulk = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), IsVisible = false };
        muxSelectAll = new CheckBox { Content = "全选可配对项" };
        bulk.Children.Add(muxSelectAll);
        muxBulkCount = Appearance.Text("已勾选 0 组", 12, "Muted"); muxBulkCount.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(muxBulkCount, 1); bulk.Children.Add(muxBulkCount);
        muxBulkBar = bulk; Grid.SetRow(bulk, 1); right.Children.Add(bulk);

        muxTableHeader = BuildMuxTableHeader();
        Grid.SetRow(muxTableHeader, 2); right.Children.Add(muxTableHeader);

        muxRowsPanel = new StackPanel();
        muxRowsScroll = new ScrollViewer { Content = muxRowsPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsVisible = false };
        muxTableEmpty = new TextBlock { Text = "选择目录后点击“扫描”", FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24) };
        Appearance.Bind(muxTableEmpty, TextBlock.ForegroundProperty, "Muted");
        var listArea = new Grid();
        listArea.Children.Add(muxRowsScroll); listArea.Children.Add(muxTableEmpty);
        Grid.SetRow(listArea, 3); right.Children.Add(listArea);

        var submitArea = new StackPanel { Spacing = 8 };
        muxRunStatus = Appearance.Text("尚未提交", 12, "Muted");
        submitArea.Children.Add(muxRunStatus);
        muxRunDetail = Appearance.Text("", 11, "Muted"); muxRunDetail.TextTrimming = TextTrimming.CharacterEllipsis; muxRunDetail.IsVisible = false;
        submitArea.Children.Add(muxRunDetail);
        muxProgress = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Height = 5 };
        Appearance.Bind(muxProgress, ProgressBar.ForegroundProperty, "Accent"); Appearance.Bind(muxProgress, ProgressBar.BackgroundProperty, "Line");
        submitArea.Children.Add(muxProgress);
        muxError = Appearance.Text("", 12, "Danger"); muxError.TextWrapping = TextWrapping.Wrap; muxError.IsVisible = false;
        submitArea.Children.Add(muxError);
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 8 };
        muxCancelButton = Appearance.NewButton("取消", "default"); muxCancelButton.IsEnabled = false; muxCancelButton.MinWidth = 78;
        muxSubmitButton = Appearance.NewButton("批量提交封装", "primary"); muxSubmitButton.IsEnabled = false; muxSubmitButton.MinWidth = 130;
        Grid.SetColumn(muxCancelButton, 1); buttons.Children.Add(muxCancelButton);
        Grid.SetColumn(muxSubmitButton, 2); buttons.Children.Add(muxSubmitButton);
        submitArea.Children.Add(buttons);
        Grid.SetRow(submitArea, 4); right.Children.Add(submitArea);
        var rightCard = Card(right);
        Grid.SetColumn(rightCard, 1); grid.Children.Add(rightCard);

        muxPage = grid;
        Grid.SetRow(muxPage, 0); Grid.SetRowSpan(muxPage, 2); muxPage.IsVisible = false;
        mediaBody.Children.Add(muxPage);
        WireMuxEvents();
        UpdateMuxLanguageUi();
        UpdateMuxOutHint();
        UpdateMuxOverwriteUi();
    }

    static Control PathField(TextBox box, Button browse)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        row.Children.Add(box);
        Grid.SetColumn(browse, 1); row.Children.Add(browse);
        return row;
    }

    static Control BuildMuxTableHeader()
    {
        var border = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 6), IsVisible = false };
        Appearance.Bind(border, Border.BorderBrushProperty, "Line");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("32,1.1*,1.2*,86"), ColumnSpacing = 8 };
        var video = Appearance.Text("MKV 视频", 12, "Muted"); video.FontWeight = FontWeight.SemiBold; Grid.SetColumn(video, 1); row.Children.Add(video);
        var sub = Appearance.Text("SUP 字幕（可下拉选择）", 12, "Muted"); sub.FontWeight = FontWeight.SemiBold; Grid.SetColumn(sub, 2); row.Children.Add(sub);
        var match = Appearance.Text("匹配", 12, "Muted"); match.FontWeight = FontWeight.SemiBold; match.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(match, 3); row.Children.Add(match);
        border.Child = row;
        return border;
    }

    void WireMuxEvents()
    {
        muxPickVideo.Click += async (_, _) => await PickMuxFolderAsync(muxVideoDir, "选择 MKV 视频目录");
        muxPickSup.Click += async (_, _) => await PickMuxFolderAsync(muxSupDir, "选择 SUP 字幕目录");
        muxPickOut.Click += async (_, _) =>
        {
            string? dir = await PickFolderAsync("选择输出父目录");
            if (dir != null) muxOutDir.Text = dir;
        };
        muxPickTool.Click += async (_, _) =>
        {
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "选择 mkvmerge",
                    AllowMultiple = false,
                    FileTypeFilter =
                    [
                        new FilePickerFileType("mkvmerge") { Patterns = ["mkvmerge", "mkvmerge.exe"] },
                        new FilePickerFileType("所有文件") { Patterns = ["*"] }
                    ]
                });
                string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
                if (string.IsNullOrWhiteSpace(path)) return;
                muxTool.Text = path;
                muxToolHint.IsVisible = false;
            }
            catch (Exception ex)
            {
                ShowMuxError("选择 mkvmerge 失败：" + ex.Message);
            }
        };
        OnTextChangedNow(muxVideoDir, _ =>
        {
            if (muxSyncingFields) return;
            muxVideoTouched = true;
            if (!muxOutTouched)
            {
                muxSyncingFields = true;
                muxOutDir.Text = muxVideoDir.Text ?? "";
                muxSyncingFields = false;
            }
            UpdateMuxOutHint();
            OnMuxDirectoriesEdited();
        });
        OnTextChangedNow(muxSupDir, _ =>
        {
            if (muxSyncingFields) return;
            muxSupTouched = true;
            if (!muxVideoTouched)
            {
                muxSyncingFields = true;
                muxVideoDir.Text = muxSupDir.Text ?? "";
                if (!muxOutTouched) muxOutDir.Text = muxVideoDir.Text;
                muxSyncingFields = false;
            }
            UpdateMuxOutHint();
            OnMuxDirectoriesEdited();
        });
        OnTextChangedNow(muxOutDir, _ =>
        {
            if (muxSyncingFields) return;
            muxOutTouched = true;
            UpdateMuxOutHint();
        });
        OnTextChangedNow(muxTool, _ => { if (!muxSyncingFields) muxToolHint.IsVisible = false; });
        muxLanguageCombo.SelectionChanged += (_, _) => UpdateMuxLanguageUi();
        muxOverwrite.IsCheckedChanged += (_, _) => { if (muxOverwrite != null) UpdateMuxOverwriteUi(); };
        muxScanButton.Click += async (_, _) => await RunMuxScanAsync(false);
        muxSubmitButton.Click += async (_, _) => await SubmitMuxAsync();
        muxCancelButton.Click += (_, _) => RequestMuxCancel();
        muxSelectAll.Click += (_, _) =>
        {
            if (muxSyncingRows || muxRunning || muxPreparing || muxScanning) return;
            bool target = muxSelectAll.IsChecked == true;
            foreach (var row in muxRows)
            {
                if (row.Subtitle.Length == 0) continue;
                row.Checked = target;
            }
            HideMuxError();
            RefreshMuxState();
        };
    }

    void OnMuxActivated()
    {
        if (!muxRunning && !muxPreparing) SyncMuxDefaultsFromWorkbench();
        if (!muxInitialized)
        {
            muxInitialized = true;
            _ = DetectMuxToolAsync();
        }
        if (!muxRunning && !muxPreparing && !muxScanning && MuxDirsReady() && muxRows.Count == 0 && muxLastAutoKey != MuxDirKey())
            _ = RunMuxScanAsync(true);
    }

    void SyncMuxDefaultsFromWorkbench()
    {
        string fallback = DefaultOutputDirectory();
        string currentSup = (muxSupDir.Text ?? "").Trim();
        string currentVideo = (muxVideoDir.Text ?? "").Trim();
        string currentOut = (muxOutDir.Text ?? "").Trim();
        string nextSup = muxSupTouched ? currentSup : fallback;
        string nextVideo = muxVideoTouched ? currentVideo : nextSup;
        string nextOut = muxOutTouched ? currentOut : nextVideo;
        bool dirsChanged = !SamePath(nextSup, currentSup) || !SamePath(nextVideo, currentVideo);
        bool outChanged = !SamePath(nextOut, currentOut);
        if (!dirsChanged && !outChanged) return;
        muxSyncingFields = true;
        muxSupDir.Text = nextSup;
        muxVideoDir.Text = nextVideo;
        muxOutDir.Text = nextOut;
        muxSyncingFields = false;
        UpdateMuxOutHint();
        if (dirsChanged) ClearMuxResults();
    }

    string MuxDirKey() => (muxVideoDir.Text ?? "").Trim() + "\n" + (muxSupDir.Text ?? "").Trim();

    bool MuxDirsReady()
    {
        string video = (muxVideoDir.Text ?? "").Trim();
        string sup = (muxSupDir.Text ?? "").Trim();
        return video.Length > 0 && sup.Length > 0 && Path.IsPathFullyQualified(video) && Path.IsPathFullyQualified(sup);
    }

    void OnMuxDirectoriesEdited()
    {
        if (muxRunning || muxPreparing) return;
        ClearMuxResults();
    }

    void SetMuxTestDirectory(string dir)
    {
        muxSyncingFields = true;
        muxVideoTouched = muxSupTouched = muxOutTouched = true;
        muxVideoDir.Text = dir;
        muxSupDir.Text = dir;
        muxOutDir.Text = dir;
        muxSyncingFields = false;
        muxSyncingRows = true;
        muxLanguageCombo.SelectedIndex = Math.Max(0, muxLanguageItems.FindIndex(item => string.Equals(item.Code, "zh-Hans", StringComparison.OrdinalIgnoreCase)));
        muxLanguageCustom.Text = "";
        muxSyncingRows = false;
        muxOverwrite.IsChecked = false;
        UpdateMuxLanguageUi();
        UpdateMuxOutHint();
        UpdateMuxOverwriteUi();
        muxLastAutoKey = "";
        ClearMuxResults();
        if (MuxDirsReady() && !mediaClosed) _ = RunMuxScanAsync(true);
    }

    void UpdateMuxLanguageUi()
    {
        var item = muxLanguageCombo.SelectedItem as LanguageItem;
        muxLanguageCustom.IsVisible = item?.Code == CustomLanguageCode;
    }

    void UpdateMuxOutHint()
    {
        string parent = (muxOutDir.Text ?? "").Trim();
        muxOutHint.Text = "成品目录：" + (parent.Length > 0 ? JoinChild(parent, "已封装") : JoinPathPlaceholder());
    }

    static string JoinPathPlaceholder() => "（输出父目录）" + Path.DirectorySeparatorChar + "已封装";

    void UpdateMuxOverwriteUi()
    {
        bool overwrite = muxOverwrite.IsChecked == true;
        muxOverwriteWarn.IsVisible = overwrite;
        muxOutHint.IsVisible = !overwrite;
        RefreshMuxState();
    }

    void UpdateMuxScanResultMessage(string message, bool error = false)
    {
        muxTableEmpty.Text = message;
        Appearance.Bind(muxTableEmpty, TextBlock.ForegroundProperty, error ? "Danger" : "Muted");
        muxTableEmpty.IsVisible = message.Length > 0;
        muxRowsScroll.IsVisible = message.Length == 0;
    }

    void ClearMuxResults()
    {
        if (muxRowsPanel == null) return;
        muxScanVersion++;
        muxScanning = false;
        muxRows = [];
        muxSubtitles = [];
        muxRowsPanel.Children.Clear();
        muxLastAutoKey = "";
        muxSummary.Text = "尚未扫描";
        muxBulkBar.IsVisible = false;
        muxTableHeader.IsVisible = false;
        UpdateMuxScanResultMessage("选择目录后点击“扫描”");
        HideMuxError();
        muxProgress.Value = 0;
        muxRunStatus.Text = "尚未提交";
        muxRunDetail.IsVisible = false;
        RefreshMuxState();
    }

    void RefreshMuxState()
    {
        if (muxSubmitButton == null) return;
        bool edit = !muxRunning && !muxPreparing;
        muxVideoDir.IsEnabled = edit;
        muxPickVideo.IsEnabled = edit;
        muxSupDir.IsEnabled = edit;
        muxPickSup.IsEnabled = edit;
        bool outEnabled = edit && muxOverwrite.IsChecked != true;
        muxOutDir.IsEnabled = outEnabled;
        muxPickOut.IsEnabled = outEnabled;
        muxOverwrite.IsEnabled = edit;
        muxLanguageCombo.IsEnabled = edit;
        muxLanguageCustom.IsEnabled = edit;
        muxTool.IsEnabled = edit;
        muxPickTool.IsEnabled = edit;
        muxScanButton.IsEnabled = edit && !muxScanning;
        muxCancelButton.IsEnabled = muxRunning;

        int paired = 0, checkedCount = 0;
        muxSyncingRows = true;
        foreach (var row in muxRows)
        {
            if (row.Subtitle.Length > 0) paired++;
            if (row.Checked && row.Subtitle.Length > 0) checkedCount++;
            if (row.Ui == null) continue;
            row.Ui.Check.IsChecked = row.Checked && row.Subtitle.Length > 0;
            row.Ui.Check.IsEnabled = edit && row.Subtitle.Length > 0;
            row.Ui.Combo.IsEnabled = edit;
        }
        muxSelectAll.IsChecked = paired > 0 && checkedCount == paired;
        muxSelectAll.IsEnabled = edit && !muxScanning && paired > 0;
        muxSyncingRows = false;
        muxBulkCount.Text = $"已勾选 {checkedCount} 组";
        muxSubmitButton.IsEnabled = edit && !muxScanning && checkedCount > 0;
    }

    async Task DetectMuxToolAsync()
    {
        string found = "";
        try { found = await Task.Run(() => DesktopMux.FindTool()) ?? ""; } catch { }
        if (mediaClosed || muxTool == null) return;
        if (!string.IsNullOrWhiteSpace(muxTool.Text))
        {
            muxToolField.IsVisible = true;
            return;
        }
        if (!string.IsNullOrWhiteSpace(found))
        {
            muxSyncingFields = true;
            muxTool.Text = found;
            muxSyncingFields = false;
            muxToolHint.IsVisible = false;
            muxToolField.IsVisible = false;
        }
        else
        {
            muxToolField.IsVisible = true;
        }
    }

    async Task PickMuxFolderAsync(TextBox target, string title)
    {
        string? dir = await PickFolderAsync(title);
        if (dir == null) return;
        target.Text = dir;
        if (!muxRunning && !muxPreparing && MuxDirsReady()) _ = RunMuxScanAsync(true);
    }

    async Task RunMuxScanAsync(bool auto)
    {
        if (muxRunning || muxPreparing) return;
        string videoDir = (muxVideoDir.Text ?? "").Trim();
        string supDir = (muxSupDir.Text ?? "").Trim();
        if (videoDir.Length == 0 || supDir.Length == 0)
        {
            if (!auto) ShowMuxError("请先选择 MKV 视频目录与 SUP 字幕目录。");
            return;
        }
        if (!Path.IsPathFullyQualified(videoDir) || !Path.IsPathFullyQualified(supDir))
        {
            if (!auto) ShowMuxError("目录须为绝对路径。");
            return;
        }
        int version = ++muxScanVersion;
        muxScanning = true;
        muxLastAutoKey = videoDir + "\n" + supDir;
        muxRows = [];
        muxSubtitles = [];
        muxRowsPanel.Children.Clear();
        muxBulkBar.IsVisible = false;
        muxTableHeader.IsVisible = false;
        muxSummary.Text = "正在扫描…";
        UpdateMuxScanResultMessage("正在扫描并配对…");
        HideMuxError();
        muxProgress.Value = 0;
        muxRunStatus.Text = "尚未提交";
        muxRunDetail.IsVisible = false;
        RefreshMuxState();
        try
        {
            var result = await Task.Run(() =>
            {
                string[] videos = DesktopMux.Scan(videoDir, ".mkv") ?? [];
                string[] subs = DesktopMux.Scan(supDir, ".sup") ?? [];
                MuxPair[] pairs = DesktopMux.Match(videos, subs) ?? [];
                return (Videos: videos, Subs: subs, Pairs: pairs);
            });
            if (version != muxScanVersion || muxRunning || mediaClosed) return;
            muxScanning = false;
            muxSubtitles = result.Subs;
            BuildMuxRows(result.Pairs, result.Videos.Length);
            RefreshMuxState();
        }
        catch (Exception ex)
        {
            if (version != muxScanVersion) return;
            muxScanning = false;
            muxRows = [];
            muxSubtitles = [];
            muxRowsPanel.Children.Clear();
            muxBulkBar.IsVisible = false;
            muxTableHeader.IsVisible = false;
            muxSummary.Text = "扫描失败";
            UpdateMuxScanResultMessage("扫描失败：" + ex.Message, true);
            HideMuxError();
            RefreshMuxState();
        }
    }

    void BuildMuxRows(MuxPair[] pairs, int videoCount)
    {
        muxRows = [];
        muxRowsPanel.Children.Clear();
        foreach (var pair in pairs)
        {
            if (string.IsNullOrWhiteSpace(pair.Video)) continue;
            string match = string.IsNullOrWhiteSpace(pair.MatchKind) ? "none" : pair.MatchKind;
            string subtitle = string.IsNullOrWhiteSpace(pair.Subtitle) ? "" : pair.Subtitle;
            bool matched = (match == "exact" || match == "keyword") && subtitle.Length > 0;
            var state = new MuxRowState
            {
                Video = pair.Video,
                MatchKind = match,
                OriginalSubtitle = subtitle,
                Subtitle = subtitle,
                Checked = matched
            };
            state.Ui = CreateMuxRow(state);
            muxRows.Add(state);
            muxRowsPanel.Children.Add(state.UiRoot);
        }
        bool hasRows = muxRows.Count > 0;
        muxBulkBar.IsVisible = hasRows;
        muxTableHeader.IsVisible = hasRows;
        muxSummary.Text = hasRows ? $"{muxRows.Count} 个 MKV · {muxSubtitles.Length} 个 SUP" : "0 个 MKV";
        if (hasRows) UpdateMuxScanResultMessage("");
        else UpdateMuxScanResultMessage(videoCount > 0 ? "未找到可配对的 MKV 视频" : "未找到 MKV 视频");
    }

    string MuxMatchText(string kind) => kind switch { "exact" => "精确匹配", "keyword" => "关键词匹配", "ambiguous" => "待确认", "none" => "无匹配", _ => "未匹配" };
    string MuxMatchColor(string kind) => kind switch { "exact" or "keyword" => "Success", "ambiguous" => "Accent", _ => "Muted" };

    List<SubChoice> BuildMuxSubtitleChoices(MuxRowState state)
    {
        var choices = new List<SubChoice>();
        string placeholder = state.MatchKind == "ambiguous" ? "请选择字幕…" : state.MatchKind == "none" ? "手动选择字幕…" : "不选择字幕";
        choices.Add(new SubChoice("", placeholder));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string key = CleanDirFilePath(path);
            if (!seen.Add(key)) return;
            choices.Add(new SubChoice(key, Path.GetFileName(key)));
        }
        Add(state.Subtitle);
        Add(state.OriginalSubtitle);
        foreach (string sub in muxSubtitles) Add(sub);
        return choices;
    }

    MuxRowUi CreateMuxRow(MuxRowState state)
    {
        var root = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 8) };
        Appearance.Bind(root, Border.BorderBrushProperty, "Line");
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("32,1.1*,1.2*,86"), ColumnSpacing = 8, RowDefinitions = new RowDefinitions("Auto,Auto") };
        var check = new CheckBox { IsChecked = state.Checked, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        Grid.SetColumn(check, 0); grid.Children.Add(check);
        var video = Appearance.Text(Path.GetFileName(state.Video), 12.5); video.TextTrimming = TextTrimming.CharacterEllipsis; ToolTip.SetTip(video, state.Video);
        Grid.SetColumn(video, 1); grid.Children.Add(video);
        var choices = BuildMuxSubtitleChoices(state);
        var combo = new ComboBox
        {
            ItemsSource = choices,
            SelectedIndex = Math.Max(0, choices.FindIndex(choice => choice.Path.Length > 0 && SamePath(choice.Path, state.Subtitle))),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 34,
            MaxDropDownHeight = 240,
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<SubChoice>((choice, _) =>
            {
                var text = Appearance.Text(choice?.Label ?? "", 12.5); text.TextTrimming = TextTrimming.CharacterEllipsis; text.TextWrapping = TextWrapping.NoWrap; return text;
            })
        };
        Grid.SetColumn(combo, 2); grid.Children.Add(combo);
        var status = Appearance.Text(MuxMatchText(state.MatchKind), 11.5, MuxMatchColor(state.MatchKind));
        status.HorizontalAlignment = HorizontalAlignment.Right; status.VerticalAlignment = VerticalAlignment.Center; status.TextAlignment = TextAlignment.Right;
        Grid.SetColumn(status, 3); grid.Children.Add(status);
        var error = Appearance.Text("", 11, "Danger"); error.TextWrapping = TextWrapping.Wrap; error.IsVisible = false; error.Margin = new Thickness(0, 4, 0, 0);
        Grid.SetRow(error, 1); Grid.SetColumn(error, 2); Grid.SetColumnSpan(error, 2); grid.Children.Add(error);
        root.Child = grid;
        var ui = new MuxRowUi { Check = check, Combo = combo, Status = status, Error = error };
        state.Ui = ui;
        state.UiRoot = root;
        UpdateMuxRowPresentation(state);

        check.IsCheckedChanged += (_, _) =>
        {
            if (muxSyncingRows || muxRunning || muxPreparing) return;
            state.Checked = check.IsChecked == true && state.Subtitle.Length > 0;
            if (state.Checked && state.Subtitle.Length == 0) state.Checked = false;
            HideMuxError();
            RefreshMuxState();
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (muxSyncingRows || muxRunning || muxPreparing) return;
            var choice = combo.SelectedItem as SubChoice;
            state.Subtitle = choice?.Path ?? "";
            state.Checked = state.Subtitle.Length > 0;
            ClearMuxRowError(state);
            HideMuxError();
            UpdateMuxRowPresentation(state);
            RefreshMuxState();
        };
        return ui;
    }

    void UpdateMuxRowPresentation(MuxRowState state)
    {
        if (state.Ui == null) return;
        string text;
        string color;
        if (state.Subtitle.Length == 0)
        {
            text = MuxMatchText(state.MatchKind);
            color = MuxMatchColor(state.MatchKind);
        }
        else if (state.OriginalSubtitle.Length > 0 && SamePath(state.Subtitle, state.OriginalSubtitle) && (state.MatchKind == "exact" || state.MatchKind == "keyword"))
        {
            text = MuxMatchText(state.MatchKind);
            color = "Success";
        }
        else
        {
            text = "手动配对";
            color = "Accent";
        }
        state.Ui.Status.Text = text;
        Appearance.Bind(state.Ui.Status, TextBlock.ForegroundProperty, color);
    }

    void SetMuxRowStatus(MuxRowState state, string text, string color)
    {
        if (state.Ui == null) return;
        state.Ui.Status.Text = text;
        Appearance.Bind(state.Ui.Status, TextBlock.ForegroundProperty, color);
    }

    void ClearMuxRowError(MuxRowState state)
    {
        if (state.Ui == null) return;
        state.Ui.Error.Text = "";
        state.Ui.Error.IsVisible = false;
    }

    void SetMuxRowError(MuxRowState state, string message)
    {
        if (state.Ui == null) return;
        state.Ui.Error.Text = message;
        state.Ui.Error.IsVisible = message.Length > 0;
    }

    void ShowMuxError(string message)
    {
        muxError.Text = message;
        muxError.IsVisible = message.Length > 0;
    }

    void HideMuxError()
    {
        if (muxError == null) return;
        muxError.IsVisible = false;
        muxError.Text = "";
    }

    void RequestMuxCancel()
    {
        var run = muxRun;
        if (run == null) return;
        try { run.Cancel(); } catch { }
        if (muxCancelButton != null) muxCancelButton.IsEnabled = false;
        if (muxRunStatus != null) muxRunStatus.Text = "正在取消…";
    }

    void UpdateMuxToolHint(string message)
    {
        muxToolHint.Text = message;
        muxToolHint.IsVisible = message.Length > 0;
    }

    async Task<string?> ResolveMuxToolAsync()
    {
        string manual = (muxTool.Text ?? "").Trim();
        if (manual.Length > 0)
        {
            bool exists = await Task.Run(() => File.Exists(manual));
            if (!exists)
            {
                muxToolField.IsVisible = true;
                UpdateMuxToolHint("mkvmerge 路径不存在，请重新选择。");
                return null;
            }
            muxToolHint.IsVisible = false;
            return manual;
        }
        string found = "";
        try { found = await Task.Run(() => DesktopMux.FindTool()) ?? ""; } catch { }
        if (string.IsNullOrWhiteSpace(found))
        {
            muxToolField.IsVisible = true;
            return null;
        }
        muxSyncingFields = true;
        muxTool.Text = found;
        muxSyncingFields = false;
        muxToolHint.IsVisible = false;
        muxToolField.IsVisible = false;
        return found;
    }

    async Task SubmitMuxAsync()
    {
        if (muxRunning || muxPreparing || muxScanning || mediaClosed) return;
        muxPreparing = true;
        HideMuxError();
        RefreshMuxState();
        try
        {
            var selected = muxRows.Where(row => row.Checked && row.Subtitle.Length > 0).ToList();
            if (selected.Count == 0)
            {
                muxPreparing = false; RefreshMuxState();
                ShowMuxError("请先勾选至少一组已配对的视频与 SUP 字幕。");
                return;
            }
            string language;
            var languageItem = muxLanguageCombo.SelectedItem as LanguageItem;
            if (languageItem?.Code == CustomLanguageCode)
            {
                language = (muxLanguageCustom.Text ?? "").Trim();
                if (language.Length == 0)
                {
                    muxPreparing = false; RefreshMuxState();
                    ShowMuxError("请填写自定义语言代码，例如 nl、pt-BR。");
                    muxLanguageCustom.Focus();
                    return;
                }
                if (language.Length > 35 || !language.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
                {
                    muxPreparing = false; RefreshMuxState();
                    ShowMuxError("语言代码无效：只能包含字母、数字和连字符，例如 nl、pt-BR。");
                    muxLanguageCustom.Focus();
                    return;
                }
            }
            else language = languageItem?.Code ?? "zh-Hans";

            bool overwrite = muxOverwrite.IsChecked == true;
            string outParent = (muxOutDir.Text ?? "").Trim();
            if (!overwrite)
            {
                if (outParent.Length == 0)
                {
                    muxPreparing = false; RefreshMuxState();
                    ShowMuxError("请选择输出父目录。");
                    return;
                }
                if (!Path.IsPathFullyQualified(outParent))
                {
                    muxPreparing = false; RefreshMuxState();
                    ShowMuxError("输出父目录须为绝对路径。");
                    return;
                }
            }

            string? tool = await ResolveMuxToolAsync();
            if (mediaClosed)
            {
                muxPreparing = false;
                return;
            }
            if (tool == null)
            {
                muxPreparing = false; RefreshMuxState();
                ShowMuxError("未找到 mkvmerge，请选择 mkvmerge(.exe) 路径。");
                return;
            }
            if (overwrite)
            {
                bool confirmed = await ConfirmMuxOverwriteAsync(selected.Select(row => row.Video).ToArray());
                if (!confirmed || mediaClosed)
                {
                    muxPreparing = false; RefreshMuxState();
                    return;
                }
            }

            var submitted = selected.ToList();
            muxRunning = true;
            muxPreparing = false;
            var run = new CancellationTokenSource();
            muxRun = run;
            var token = run.Token;
            int runId = ++muxRunVersion;
            int success = 0, failed = 0;
            try
            {
                foreach (var row in submitted)
                {
                    ClearMuxRowError(row);
                    SetMuxRowStatus(row, "等待", "Muted");
                }
                muxProgress.Value = 0;
                muxRunDetail.IsVisible = false;
                muxRunDetail.Text = "";
                muxError.IsVisible = false;
                muxRunStatus.Text = $"正在封装 0 / {submitted.Count}…";
                RefreshMuxState();
                for (int i = 0; i < submitted.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var row = submitted[i];
                    SetMuxRowStatus(row, "封装中…", "Accent");
                    muxRunStatus.Text = $"正在封装 {i + 1} / {submitted.Count}：{Path.GetFileName(row.Video)}";
                    var log = new StringBuilder();
                    System.Action<string> logAction = line =>
                    {
                        if (string.IsNullOrWhiteSpace(line)) return;
                        lock (log) { if (log.Length < 12000) log.AppendLine(line.Trim()); }
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (!muxRunning || runId != muxRunVersion || mediaClosed) return;
                            muxRunDetail.Text = line.Trim();
                            muxRunDetail.IsVisible = true;
                        });
                    };
                    try
                    {
                        string output = await Task.Run(() => DesktopMux.Run(tool, row.Video, row.Subtitle, outParent, language, overwrite, logAction, token), token);
                        success++;
                        SetMuxRowStatus(row, "完成", "Success");
                        ToolTip.SetTip(row.UiRoot, string.IsNullOrWhiteSpace(output) ? "已完成" : output);
                    }
                    catch (OperationCanceledException)
                    {
                        SetMuxRowStatus(row, "已取消", "Muted");
                        throw;
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        string message = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                        SetMuxRowError(row, message);
                        SetMuxRowStatus(row, "失败", "Danger");
                    }
                    muxProgress.Value = (i + 1) * 100.0 / submitted.Count;
                    await Task.Yield();
                }
                muxProgress.Value = 100;
                muxRunStatus.Text = failed == 0 ? $"封装完成：成功 {success} 项。" : $"封装完成：成功 {success} 项，失败 {failed} 项。";
                if (failed > 0) ShowMuxError(failed == 1 ? "有 1 项封装失败，详情见标记为失败的行。" : $"有 {failed} 项封装失败，详情见标记为失败的行。");
            }
            catch (OperationCanceledException)
            {
                muxRunStatus.Text = $"已取消：成功 {success} 项，失败 {failed} 项。";
                foreach (var row in submitted)
                {
                    if (row.Ui?.Status.Text == "等待" || row.Ui?.Status.Text == "封装中…") SetMuxRowStatus(row, "已取消", "Muted");
                }
            }
            catch (Exception ex)
            {
                ShowMuxError("封装失败：" + ex.Message);
                muxRunStatus.Text = "封装失败";
            }
            finally
            {
                muxRunning = false;
                muxRunVersion++;
                muxRun = null;
                try { run.Dispose(); } catch { }
                foreach (var row in submitted) row.Checked = false;
                muxOverwrite.IsChecked = false;
                muxRunDetail.IsVisible = false;
                UpdateMuxOverwriteUi();
                RefreshMuxState();
                if (closeAfterMux)
                {
                    closeAfterMux = false;
                    Close();
                }
            }
        }
        catch (Exception ex)
        {
            ShowMuxError("无法开始封装：" + ex.Message);
        }
        finally
        {
            muxPreparing = false;
            if (!mediaClosed && muxSubmitButton != null) RefreshMuxState();
        }
    }

    async Task<bool> ConfirmMuxOverwriteAsync(IReadOnlyList<string> paths)
    {
        var dialog = new Window { Title = "确认覆盖源视频", Width = 720, Height = 480, MinWidth = 520, MinHeight = 360, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
        Appearance.Style(dialog);
        var root = new Grid { Margin = new Thickness(18), RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 10 };
        var warn = Appearance.Text("覆盖后，原文件无法恢复。", 15, "Danger"); warn.FontWeight = FontWeight.SemiBold;
        root.Children.Add(warn);
        var description = Appearance.Text($"将用封装后的 MKV 替换以下 {paths.Count} 个源视频（不创建备份）：", 13); description.TextWrapping = TextWrapping.Wrap;
        Grid.SetRow(description, 1); root.Children.Add(description);
        var listPanel = new StackPanel { Spacing = 6 };
        foreach (string path in paths)
        {
            var item = Appearance.Text(path, 12); item.FontFamily = new FontFamily("Menlo,Consolas,monospace"); item.TextWrapping = TextWrapping.Wrap;
            listPanel.Children.Add(item);
        }
        var scroll = new ScrollViewer { Content = listPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var listCard = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10), Child = scroll };
        Appearance.Bind(listCard, Border.BackgroundProperty, "Panel2"); Appearance.Bind(listCard, Border.BorderBrushProperty, "Line");
        Grid.SetRow(listCard, 2); root.Children.Add(listCard);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = Appearance.NewButton("取消", "default"); cancel.IsDefault = true; cancel.IsCancel = true; cancel.MinWidth = 88;
        var confirm = Appearance.NewButton($"确认覆盖（{paths.Count}）", "danger"); confirm.MinWidth = 126;
        cancel.Click += (_, _) => dialog.Close(false);
        confirm.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(cancel); buttons.Children.Add(confirm);
        Grid.SetRow(buttons, 3); root.Children.Add(buttons);
        dialog.Content = root;
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) { dialog.Close(false); e.Handled = true; } };
        dialog.Opened += (_, _) => cancel.Focus();
        try { return await dialog.ShowDialog<bool>(this); }
        catch { return false; }
    }
}
