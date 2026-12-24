using System.ComponentModel;
using Keyboard = System.Windows.Input.Keyboard;
using ModifierKeys = System.Windows.Input.ModifierKeys;
using Mouse = System.Windows.Input.Mouse;
using MouseButtonState = System.Windows.Input.MouseButtonState;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Windows.Data;
using AnikiVisualPackCreator.Infrastructure;
using static AnikiVisualPackCreator.Localization.ExpertPaletteText;
using Image = System.Windows.Controls.Image;
using Panel = System.Windows.Controls.Panel; using TextBox = System.Windows.Controls.TextBox;
using ListBox = System.Windows.Controls.ListBox;
using System.Globalization;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Interop;
using AnikiVisualPackCreator.Services;
namespace AnikiVisualPackCreator;
public sealed class ExpertPaletteWindow : Window
{
    readonly Image themeImage = new(){Stretch=Stretch.Uniform};
    readonly TextBlock sceneCaption = new(){TextWrapping=TextWrapping.Wrap,Foreground=Muted};
    readonly TextBlock customizationCount = new(){Foreground=Muted,VerticalAlignment=VerticalAlignment.Center};
    readonly Dictionary<string,string> originalOverrides;
    ColorPackWindow? previewRenderer;
    System.Windows.Threading.DispatcherTimer? previewTimer;
    System.Windows.Controls.ComboBox sceneSelector = null!;
    Button beforeButton = null!, afterButton = null!;
    bool syncingScene;
    readonly Dictionary<string,string> swatchMarkup = new();
    static Brush Accent => ThemeBrush("AccentBrush");
    static Brush Muted => ThemeBrush("MutedTextBrush");
    static Brush ThemeBrush(string key) => (Brush)System.Windows.Application.Current.FindResource(key);
    static Brush B(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    internal static void SetButtonIcon(Button button, string geometry, string? label = null)
    {
        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(geometry), Width = 15, Height = 15,
            Stretch = Stretch.Uniform, StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center
        };
        icon.SetBinding(System.Windows.Shapes.Path.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
        string name = label ?? button.Content?.ToString() ?? "";
        System.Windows.Automation.AutomationProperties.SetName(button,name);
        if(label == null)
        {
            button.Content = icon;
            button.MinWidth = 30;
        }
        else
        {
            var content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            icon.Margin = new Thickness(0,0,6,0);
            content.Children.Add(icon);
            content.Children.Add(new TextBlock { Text=label, VerticalAlignment=VerticalAlignment.Center });
            button.Content = content;
        }
    }
    static Border Card(UIElement child, Thickness margin)
    {
        var card = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14), Margin = margin, Child = child };
        card.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return card;
    }
    string activeScene = "Mes jeux";
    bool compareOriginal;
    readonly TextBlock previewNotice = new(){ TextWrapping=TextWrapping.Wrap, Foreground=Muted, VerticalAlignment=VerticalAlignment.Center };
    Button locateButton = null!, solidButton = null!, gradientButton = null!, addColorButton = null!, resetButton = null!;
    string? recommendedScene;
    DateTime highlightUntil;
    System.Windows.Threading.DispatcherTimer? highlightTimer;
    sealed class ResourceEntry : INotifyPropertyChanged
    {
        public required string Key { get; init; }
        public required string Group { get; init; }
        string label="";
        public string Label { get=>label; set {label=value;PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(Label)));} }
        Brush swatch = Brushes.Transparent;
        public Brush Swatch { get => swatch; set { swatch = value; PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(Swatch))); } }
        Visibility modified = Visibility.Collapsed;
        public Visibility Modified { get => modified; set { modified = value; PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(Modified))); } }
        Brush markerBrush = Accent;
        public Brush MarkerBrush { get => markerBrush; set { markerBrush=value; PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(MarkerBrush))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    string selectedZone = "Toutes les zones";
    string searchText = "";
    readonly string automatic;
    readonly HashSet<string> recent;
    readonly Dictionary<string,XElement> baseline;
    readonly ListBox list = new() { Background = Brushes.Transparent, Foreground = ThemeBrush("TextBrush"), BorderThickness = new Thickness(0) };
    readonly StackPanel fields=new();
    readonly StackPanel gradientFields=new();
    readonly StackPanel colorFields=new();
    readonly StackPanel precisionFields=new();
    Button editElementButton = null!;
    Border gradientGroup=null!, colorGroup=null!, propertiesGroup=null!;
    ScrollViewer workshopScroll=null!;
    Grid workshopTools=null!;
    bool workshopHasGradient;
    int workshopArrangement=-1;

    void ArrangeWorkshopTools()
    {
        bool sideBySide=workshopHasGradient && workshopTools.ActualWidth>=580;
        int arrangement=sideBySide?2:workshopHasGradient?1:0;
        if(workshopArrangement==arrangement)return;
        workshopArrangement=arrangement;
        workshopTools.ColumnDefinitions[0].Width=new GridLength(1,GridUnitType.Star);
        workshopTools.ColumnDefinitions[1].Width=sideBySide?new GridLength(1,GridUnitType.Star):new GridLength(0);
        Grid.SetRow(gradientGroup,0); Grid.SetColumn(gradientGroup,0);
        Grid.SetRow(colorGroup,workshopHasGradient&&!sideBySide?1:0);
        Grid.SetColumn(colorGroup,sideBySide?1:0);
        gradientGroup.Margin=sideBySide?new Thickness(0,0,6,0):new Thickness(0,0,0,6);
        colorGroup.Margin=sideBySide?new Thickness(6,0,0,0):new Thickness(0);
    }

    static GridSplitter WorkshopSplitter() => new()
    {
        Width=8, HorizontalAlignment=System.Windows.HorizontalAlignment.Center,
        VerticalAlignment=VerticalAlignment.Stretch, Background=Brushes.Transparent,
        ResizeDirection=GridResizeDirection.Columns, ResizeBehavior=GridResizeBehavior.PreviousAndNext,
        ShowsPreview=true,
        Template=(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='GridSplitter'><Grid Background='Transparent'><Border Width='3' Height='60' CornerRadius='2' Background='#606060' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid></ControlTemplate>")
    };
    readonly Border sample = new() { Height = 28, CornerRadius = new CornerRadius(5) };
    readonly Border originalSample = new() { Height = 28, CornerRadius = new CornerRadius(5) };
    readonly TextBlock info=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,4)};
    readonly TextBlock usage=new(){TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=11,Margin=new Thickness(0,0,0,6)};
    readonly TextBlock opacityHint=new(){Foreground=Accent,TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,2,0,8),Visibility=Visibility.Collapsed};
    readonly TextBlock error=new(){Foreground=Brushes.Salmon,TextWrapping=TextWrapping.Wrap};
    XElement? edited;
    XElement? selectedStop;
    Canvas? stopTrack;
    Border? gradientRamp;
    WrapPanel? stopChips;
    string? key;
    bool loading;
    readonly Stack<Dictionary<string,string>> undo = new(), redo = new();
    Button undoButton = null!, redoButton = null!;
    bool gestureRecorded;
    void UpdateHistory()
    {
        undoButton.IsEnabled = undo.Count > 0;
        redoButton.IsEnabled = redo.Count > 0;
    }
    void RecordChange(bool groupGesture = true)
    {
        if (groupGesture && Mouse.LeftButton == MouseButtonState.Pressed)
        {
            if (gestureRecorded) return;
            gestureRecorded = true;
        }
        undo.Push(new(Result));
        redo.Clear();
        UpdateHistory();
    }
    void RestoreHistory(Stack<Dictionary<string,string>> from, Stack<Dictionary<string,string>> to)
    {
        if (from.Count == 0) return;
        to.Push(new(Result));
        var snapshot = from.Pop();
        Result.Clear();
        foreach (var pair in snapshot) Result.Add(pair.Key, pair.Value);
        compareOriginal = false;
        gestureRecorded = false;
        Populate(searchText);
        if (list.SelectedValue is string) LoadSelected();
        UpdateHistory();
        QueueThemePreview();
    }
    static DrawingBrush Checker()
    {
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(B("#4F4F4F"), null, new RectangleGeometry(new Rect(0,0,12,12))));
        drawing.Children.Add(new GeometryDrawing(B("#808080"), null, new RectangleGeometry(new Rect(0,0,6,6))));
        drawing.Children.Add(new GeometryDrawing(B("#808080"), null, new RectangleGeometry(new Rect(6,6,6,6))));
        var brush = new DrawingBrush(drawing) { TileMode=TileMode.Tile, ViewportUnits=BrushMappingMode.Absolute, Viewport=new Rect(0,0,12,12), Stretch=Stretch.Fill };
        brush.Freeze(); return brush;
    }
    static Border TransparencySample(Border sample) => new() { Background=Checker(), CornerRadius=new CornerRadius(5), Child=sample };
    void ApplyThinScrollbars(DependencyObject root)
    {
        for (int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
        {
            var child=VisualTreeHelper.GetChild(root,i);
            if(child is System.Windows.Controls.Primitives.ScrollBar bar && bar.Orientation==System.Windows.Controls.Orientation.Vertical)
            {
                bar.Style=(Style)FindResource("PackListScrollBar"); bar.Width=5; bar.MinWidth=5;
            }
            ApplyThinScrollbars(child);
        }
    }
    public Dictionary<string,string> Result {get;}
    static readonly XNamespace X="http://schemas.microsoft.com/winfx/2006/xaml";
    static readonly XNamespace P="http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    public ExpertPaletteWindow(string automatic,Dictionary<string,string> overrides, HashSet<string>? recentlyChanged = null)
    {
        AddHandler(ToolTipService.ToolTipOpeningEvent,
            new ToolTipEventHandler((_, e) => e.Handled = true), true);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/AnikiPackCreator;component/Views/ColorPack/PaletteEditorStyles.xaml") });
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (HwndSource.FromHwnd(handle)?.CompositionTarget is { } target && Background is SolidColorBrush brush)
                target.BackgroundColor = brush.Color;
            NativeWindowAppearance.Apply(this);
        };
        recent = recentlyChanged ?? new();
        this.automatic=automatic;baseline=ExpertColorService.Resources(automatic);Result=RetiredColorResources.Filter(overrides);originalOverrides=new(Result);
        Title = T("Aniki · Atelier couleurs"); Width = 1560; Height = 940;
        MinWidth = 480; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowState = System.Windows.WindowState.Maximized;
        SetResourceReference(BackgroundProperty, "WindowBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        PreviewMouseLeftButtonDown += (_,_)=>gestureRecorded=false;
        PreviewKeyDown += (_,e)=>{if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && Keyboard.FocusedElement is not TextBox){if(e.Key==Key.Z){RestoreHistory(undo,redo);e.Handled=true;}else if(e.Key==Key.Y){RestoreHistory(redo,undo);e.Handled=true;}}};
        var layout = new DockPanel { Margin = new Thickness(16) }; Content = layout;
        Button AddButton(Panel panel, string label, Action action)
        {
            var button = new Button { Content = T(label), Margin = new Thickness(0,0,6,4), Padding = new Thickness(12,6,12,6) };
            button.Click += (_,_) => action(); panel.Children.Add(button); return button;
        }
        var footer = new DockPanel { LastChildFill = true };
        var footerActions = new WrapPanel();
        DockPanel.SetDock(footerActions,Dock.Right); footer.Children.Add(footerActions);
        var cancelAll = AddButton(footerActions,"Annuler",()=>DialogResult=false);
        var cancelEdit = AddButton(footerActions,Loc.Get("ExpertStudioCancelEdit"),()=>{});
        var applyEdit = AddButton(footerActions,Loc.Get("ExpertStudioApplyEdit"),()=>{});
        applyEdit.Style=(Style)FindResource("ExpertPrimaryButton");
        cancelEdit.Visibility=applyEdit.Visibility=Visibility.Collapsed;
        var apply = AddButton(footerActions,"Enregistrer ces modifications",()=>
        {
            if(!string.IsNullOrEmpty(error.Text))return;
            try { ExpertColorService.Apply(automatic,Result); DialogResult=true; } catch(Exception ex) { error.Text=ex.Message; }
        });
        apply.Style = (Style)FindResource("ExpertPrimaryButton");
        var historyBar=new StackPanel { Orientation=System.Windows.Controls.Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
        undoButton=AddButton(historyBar,Loc.Get("ColorStudioUndo"),()=>RestoreHistory(undo,redo));
        undoButton.Style=(Style)FindResource("ExpertUtilityButton");
        SetButtonIcon(undoButton,"M 8,3 L 3,8 L 8,13 M 3,8 H 12 A 6,6 0 0 1 12,20",Loc.Get("ColorStudioUndo"));
        redoButton=AddButton(historyBar,Loc.Get("ColorStudioRedo"),()=>RestoreHistory(redo,undo));
        redoButton.Style=(Style)FindResource("ExpertUtilityButton");
        SetButtonIcon(redoButton,"M 16,3 L 21,8 L 16,13 M 21,8 H 12 A 6,6 0 0 0 12,20",Loc.Get("ColorStudioRedo"));
        historyBar.Children.Add(customizationCount); footer.Children.Add(historyBar); UpdateHistory();
        var footerCard = Card(footer,new Thickness(0,10,0,0));
        footerCard.Padding = new Thickness(12,8,12,8); DockPanel.SetDock(footerCard,Dock.Bottom); layout.Children.Add(footerCard);
        var header = new DockPanel();
        var badge = new TextBlock { Text=T("MODE EXPERT"), Foreground=Accent, FontSize=12, FontWeight=FontWeights.SemiBold, VerticalAlignment=VerticalAlignment.Center };
        DockPanel.SetDock(badge,Dock.Right); header.Children.Add(badge);
        header.Children.Add(new TextBlock { Text=T("Atelier couleurs"), FontSize=20, FontWeight=FontWeights.SemiBold, VerticalAlignment=VerticalAlignment.Center });
        var headerCard=Card(header,new Thickness(0,0,0,10)); headerCard.Padding=new Thickness(14,9,14,9);
        DockPanel.SetDock(headerCard,Dock.Top); layout.Children.Add(headerCard);
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new() { Width=new GridLength(295), MinWidth=235, MaxWidth=440 });
        columns.ColumnDefinitions.Add(new() { Width=new GridLength(10) });
        columns.ColumnDefinitions.Add(new() { Width=new GridLength(1,GridUnitType.Star), MinWidth=650 });
        var screenHost=new Grid();
        var screenScroll = new ScrollViewer
        {
            Content = screenHost,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        layout.Children.Add(screenScroll);
        screenScroll.Loaded += (_, _) => ApplyThinScrollbars(screenScroll);
        AdaptivePackLayout.EnableScrollChaining(screenScroll);
        screenHost.Children.Add(columns);
        var splitter = WorkshopSplitter();
        Grid.SetColumn(splitter,1); columns.Children.Add(splitter);

        var workspace=new DockPanel { LastChildFill=true };
        Grid.SetColumn(workspace,2); columns.Children.Add(workspace);
        var left = new DockPanel();
        var leftCard = Card(left, new Thickness(0));
        columns.Children.Add(leftCard);
        var navigation = new StackPanel(); DockPanel.SetDock(navigation,Dock.Top); left.Children.Add(navigation);
        navigation.Children.Add(new TextBlock { Text=Loc.Get("ExpertStudioElements"), FontSize=18, FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,0,0,12) });
        navigation.Children.Add(new TextBlock { Text=T("ZONE DU THÈME"), Foreground=Muted, FontSize=11, Margin=new Thickness(0,0,0,5) });
        var zoneNames=new[]{"Toutes les zones","Couleur principale","Navigation","Accueil","Panneaux","Pastilles","Boutons et sélection","Textes et icônes","Social","Succès","Actualités","Progression","Fonds et effets"}.Where(zone=>zone=="Toutes les zones"||baseline.Keys.Any(resource=>Labels.ContainsKey(resource)&&!CompatibilityResources.Contains(resource)&&Group(resource)==zone)).ToArray();
        var zones=new System.Windows.Controls.ComboBox { ItemsSource=zoneNames.Select(name=>T(name)).ToArray(), SelectedIndex=0, Margin=new Thickness(0,0,0,10) };
        navigation.Children.Add(zones);
        zones.SelectionChanged+=(_,_)=>{selectedZone=zones.SelectedIndex>=0?zoneNames[zones.SelectedIndex]:"Toutes les zones";Populate(searchText);};
        var search=new TextBox { Height=34, Padding=new Thickness(30,4,8,4) };
        var searchFrame=new Grid { Margin=new Thickness(0,0,0,6) };
        searchFrame.Children.Add(search);
        searchFrame.Children.Add(new System.Windows.Shapes.Path
        {
            Data=Geometry.Parse("M 10,10 A 5,5 0 1 1 0,10 A 5,5 0 1 1 10,10 M 9,14 L 14,19"),
            Stroke=Muted, StrokeThickness=1.6, Stretch=Stretch.Uniform, Width=14, Height=14,
            HorizontalAlignment=System.Windows.HorizontalAlignment.Left, VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(10,0,0,0), IsHitTestVisible=false
        });
        navigation.Children.Add(new TextBlock { Text=T("Rechercher un élément"), Foreground=Muted, FontSize=12, Margin=new Thickness(0,0,0,4) });
        navigation.Children.Add(searchFrame);
        left.Children.Add(list);
        list.Loaded+=(_,_)=>ApplyThinScrollbars(list);
        list.ItemContainerStyle=(Style)FindResource("ExpertResourceItem");
        list.ItemTemplate=(DataTemplate)FindResource("ExpertResourceLabel");
        list.GroupStyle.Add(new GroupStyle { HeaderTemplate=(DataTemplate)FindResource("ExpertResourceGroup") });
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        var center=new DockPanel(); var centerCard=Card(center,new Thickness(0)); centerCard.Padding=new Thickness(12);
        var centerHeader=new StackPanel { Margin=new Thickness(0,0,0,5) }; DockPanel.SetDock(centerHeader,Dock.Top); center.Children.Add(centerHeader);
        var titleRow=new DockPanel { Margin=new Thickness(0,0,0,2) };
        var toolbar=new WrapPanel { HorizontalAlignment=System.Windows.HorizontalAlignment.Right };
        DockPanel.SetDock(toolbar,Dock.Right); titleRow.Children.Add(toolbar);
        titleRow.Children.Add(new TextBlock { Text=Loc.Get("ColorStudioPreview"), FontSize=18, FontWeight=FontWeights.SemiBold, VerticalAlignment=VerticalAlignment.Center });
        centerHeader.Children.Add(titleRow);
        beforeButton=AddButton(toolbar,Loc.Get("ExpertStudioBefore"),()=>{compareOriginal=true;QueueThemePreview();});
        afterButton=AddButton(toolbar,Loc.Get("ExpertStudioAfter"),()=>{compareOriginal=false;QueueThemePreview();});
        
        var fullscreen=AddButton(toolbar,Loc.Get("LoginFullscreen"),ShowFullscreen);
        fullscreen.Style=(Style)FindResource("ExpertUtilityButton");
        SetButtonIcon(fullscreen,"M 8,3 H 3 V 8 M 16,3 H 21 V 8 M 21,16 V 21 H 16 M 8,21 H 3 V 16");
        sceneSelector=new System.Windows.Controls.ComboBox { ItemsSource=CurrentColorPreviewScenes.Ids.Select(CurrentColorPreviewScenes.Label).ToArray(),
            SelectedIndex=0, Margin=new Thickness(0,0,0,8) };
        sceneSelector.SelectionChanged+=(_,_)=>{if(!syncingScene&&sceneSelector.SelectedIndex>=0){activeScene=CurrentColorPreviewScenes.Ids[sceneSelector.SelectedIndex];QueueThemePreview();}};
        sceneSelector.Width=185; sceneSelector.HorizontalAlignment=System.Windows.HorizontalAlignment.Left;
        sceneSelector.Margin=new Thickness(0,0,8,0);
        var guidance=new DockPanel { LastChildFill=true };
        locateButton=new Button { Content=T("Repérer l’élément"), Padding=new Thickness(10,6,10,6), Margin=new Thickness(8,0,0,0) };
        DockPanel.SetDock(locateButton,Dock.Right); guidance.Children.Add(locateButton);
        DockPanel.SetDock(sceneSelector,Dock.Left); guidance.Children.Add(sceneSelector); guidance.Children.Add(previewNotice);
        locateButton.Click+=(_,_)=>{if(recommendedScene!=null&&key!=null){var xaml=ExpertColorService.Apply(automatic,compareOriginal?originalOverrides:Result);if(previewRenderer?.HasExpertResourceInScene(xaml,key,activeScene)!=true)activeScene=recommendedScene;BeginHighlight();QueueThemePreview();}};
        centerHeader.Children.Add(guidance);
        var previewNote=new TextBlock { Text=T("L’aperçu utilise les scènes du Creator. Les ressources partagées modifient plusieurs éléments du thème."), Foreground=Muted, FontSize=11, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,4,0,0) };
        DockPanel.SetDock(previewNote,Dock.Bottom); center.Children.Add(previewNote);
        center.Children.Add(new Border { CornerRadius=new CornerRadius(7), Background=ThemeBrush("PreviewBackdropBrush"), Padding=new Thickness(3), Child=themeImage });

        var summary=new DockPanel { LastChildFill=true };
        editElementButton=AddButton(summary,Loc.Get("ExpertStudioModifyElement"),()=>{});
        editElementButton.Style=(Style)FindResource("ExpertModifyButton");
        editElementButton.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(editElementButton,Dock.Right);
        var summarySwatch=new Border { Width=56, Height=48, CornerRadius=new CornerRadius(5) };
        summarySwatch.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding(nameof(Border.Background)){Source=sample});
        var summaryFrame=TransparencySample(summarySwatch); summaryFrame.Margin=new Thickness(0,0,12,0);
        DockPanel.SetDock(summaryFrame,Dock.Left); summary.Children.Add(summaryFrame);
        var summaryText=new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,12,0) };
        var summaryTitle=new TextBlock { FontSize=16, FontWeight=FontWeights.SemiBold, TextWrapping=TextWrapping.Wrap };
        summaryTitle.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(nameof(TextBlock.Text)){Source=info});
        var summaryUsage=new TextBlock { Foreground=Muted, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,4,0,0) };
        summaryUsage.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(nameof(TextBlock.Text)){Source=usage});
        var summaryError=new TextBlock { Foreground=Brushes.Salmon, TextWrapping=TextWrapping.Wrap };
        summaryError.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(nameof(TextBlock.Text)){Source=error});
        summaryText.Children.Add(summaryTitle); summaryText.Children.Add(summaryUsage); summaryText.Children.Add(summaryError); summary.Children.Add(summaryText);
        var summaryCard=Card(summary,new Thickness(0,10,0,0));
        DockPanel.SetDock(summaryCard,Dock.Bottom); workspace.Children.Add(summaryCard); workspace.Children.Add(centerCard);

        var editorScreen=new Grid { Visibility=Visibility.Collapsed };
        editorScreen.ColumnDefinitions.Add(new() { Width=new GridLength(1,GridUnitType.Star), MinWidth=440 });
        editorScreen.ColumnDefinitions.Add(new() { Width=new GridLength(10) });
        editorScreen.ColumnDefinitions.Add(new() { Width=new GridLength(1.25,GridUnitType.Star), MinWidth=440 });
        screenHost.Children.Add(editorScreen);
        var editorSplitter=WorkshopSplitter();
        Grid.SetColumn(editorSplitter,1); editorScreen.Children.Add(editorSplitter);
        var editorRight=new Grid();
        Grid.SetColumn(editorRight,2); editorScreen.Children.Add(editorRight);
        var workshop=new DockPanel();
        var workshopCard=Card(workshop,new Thickness(0)); workshopCard.Padding=new Thickness(14);
        editorScreen.Children.Add(workshopCard);
        var workshopHeader=new StackPanel { Margin=new Thickness(0,0,0,4) };
        workshopHeader.Children.Add(new TextBlock { Text=Loc.Get("ExpertStudioEdit"), FontSize=18, FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,0,0,3) });
        DockPanel.SetDock(workshopHeader,Dock.Top); workshop.Children.Add(workshopHeader);
        var editHeader=new DockPanel { LastChildFill=true };
        var actions=new WrapPanel { HorizontalAlignment=System.Windows.HorizontalAlignment.Left };
        solidButton=AddButton(actions,"Unie",()=>ConvertBrush(false));
        gradientButton=AddButton(actions,"Dégradé",()=>ConvertBrush(true));
        addColorButton=AddButton(actions,"+ Couleur",AddGradientStop);
        addColorButton.Style=(Style)FindResource("ExpertUtilityButton");
        editHeader.Children.Add(info); workshopHeader.Children.Add(editHeader);
        workshopHeader.Children.Add(usage); workshopHeader.Children.Add(actions);

        var groups=new StackPanel();
        workshopTools=new Grid { Margin=new Thickness(0,0,0,6) };
        workshopTools.ColumnDefinitions.Add(new()); workshopTools.ColumnDefinitions.Add(new(){Width=new GridLength(0)});
        workshopTools.RowDefinitions.Add(new(){Height=GridLength.Auto}); workshopTools.RowDefinitions.Add(new(){Height=GridLength.Auto});
        groups.Children.Add(workshopTools);
        Border GroupCard(Panel content, Thickness margin)
        {
            var card=Card(content,margin); card.Padding=new Thickness(10,7,10,7); return card;
        }
        var gradientPanel=new StackPanel();
        gradientPanel.Children.Add(new TextBlock { Text=T("Dégradé"), FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,0,0,5) });
        gradientPanel.Children.Add(gradientFields);
        gradientGroup=GroupCard(gradientPanel,new Thickness(0,0,0,6)); workshopTools.Children.Add(gradientGroup);
        colorGroup=GroupCard(colorFields,new Thickness(0)); workshopTools.Children.Add(colorGroup);
        workshopTools.SizeChanged+=(_,e)=>{if(e.WidthChanged)ArrangeWorkshopTools();};
        var properties=new StackPanel();
        properties.Children.Add(new TextBlock { Text=Loc.Get("ExpertStudioProperties"), FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,0,0,4) });
        var propertyColumns=new Grid();
        propertyColumns.ColumnDefinitions.Add(new() { Width=new GridLength(1,GridUnitType.Star) });
        propertyColumns.ColumnDefinitions.Add(new() { Width=new GridLength(1,GridUnitType.Star) });
        fields.Margin=new Thickness(0,0,14,0); propertyColumns.Children.Add(fields);
        var comparison=new StackPanel(); Grid.SetColumn(comparison,1); propertyColumns.Children.Add(comparison);
        properties.Children.Add(propertyColumns);
        var swatches=new Grid { Margin=new Thickness(0,4,0,5) }; swatches.ColumnDefinitions.Add(new()); swatches.ColumnDefinitions.Add(new());
        foreach(var pair in new[]{(Label:Loc.Get("ExpertStudioBefore"),Swatch:originalSample),(Label:Loc.Get("ExpertStudioAfter"),Swatch:sample)})
        {
            var stack=new StackPanel { Margin=new Thickness(0,0,5,0) };
            stack.Children.Add(new TextBlock { Text=pair.Label, Foreground=Muted, FontSize=11, Margin=new Thickness(0,0,0,3) });
            stack.Children.Add(TransparencySample(pair.Swatch)); Grid.SetColumn(stack,swatches.Children.Count); swatches.Children.Add(stack);
        }
        comparison.Children.Add(swatches);
        resetButton=AddButton(comparison,"Réinitialiser cet élément",()=>{if(key!=null){RecordChange(false);compareOriginal=false;Result.Remove(key);if(key=="ShadeBottom"){Result.Remove("ShadeBackground");Result.Remove("ShadeBackgroundDetails");}LoadSelected();}});
        resetButton.Style=(Style)FindResource("ExpertUtilityButton");
        SetButtonIcon(resetButton,"M 3,11 A 9,9 0 1 1 7,19 M 3,3 V 11 H 11",T("Réinitialiser cet élément"));
        resetButton.Margin=new Thickness(0,0,0,4);
        comparison.Children.Add(opacityHint); properties.Children.Add(error); properties.Children.Add(precisionFields);
        propertiesGroup=GroupCard(properties,new Thickness(0));
        groups.Children.Add(propertiesGroup);
        workshopScroll=new ScrollViewer { Content=groups, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        workshopScroll.Loaded+=(_,_)=>ApplyThinScrollbars(workshopScroll);
        workshop.Children.Add(workshopScroll);
        var overviewLayout = new AdaptivePackLayout.StackedWorkspace(columns, [leftCard, workspace]);
        var editorLayout = new AdaptivePackLayout.StackedWorkspace(editorScreen, [workshopCard, editorRight]);
        var compact = false;
        layout.SizeChanged += (_, e) =>
        {
            var nextCompact = e.NewSize.Width < 980 || e.NewSize.Height < 620;
            if (nextCompact == compact) return;
            compact = nextCompact;
            screenScroll.VerticalScrollBarVisibility = compact ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            overviewLayout.SetCompact(compact);
            editorLayout.SetCompact(compact);
            leftCard.Height = compact ? 310 : double.NaN;
            centerCard.Height = compact ? 370 : double.NaN;
            DockPanel.SetDock(footerActions, compact ? Dock.Top : Dock.Right);
            DockPanel.SetDock(toolbar, compact ? Dock.Top : Dock.Right);
            toolbar.HorizontalAlignment = compact ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Right;
        };
        Dictionary<string,string>? editSnapshot=null;
        Dictionary<string,string>[] savedUndo=Array.Empty<Dictionary<string,string>>(), savedRedo=Array.Empty<Dictionary<string,string>>();
        void OpenEditor()
        {
            if(key==null || edited==null || editSnapshot!=null)return;
            editSnapshot=new(Result); savedUndo=undo.ToArray(); savedRedo=redo.ToArray();
            undo.Clear(); redo.Clear(); UpdateHistory();
            workspace.Children.Remove(centerCard); Grid.SetRow(centerCard,0); editorRight.Children.Add(centerCard);
            columns.Visibility=Visibility.Collapsed; editorScreen.Visibility=Visibility.Visible;
            cancelAll.Visibility=apply.Visibility=Visibility.Collapsed;
            cancelEdit.Visibility=applyEdit.Visibility=Visibility.Visible;
            workshopScroll.ScrollToTop();
            screenScroll.ScrollToTop();
            compareOriginal=false; QueueThemePreview();
        }
        void CloseEditor(bool accept)
        {
            if(editSnapshot==null)return;
            if(accept)
            {
                if(!string.IsNullOrEmpty(error.Text))return;
                try { ExpertColorService.Apply(automatic,Result); } catch(Exception ex){error.Text=ex.Message;return;}
            }
            var snapshot=editSnapshot;
            bool changed=Result.Count!=snapshot.Count || Result.Any(pair=>!snapshot.TryGetValue(pair.Key,out var value)||value!=pair.Value);
            undo.Clear(); redo.Clear();
            foreach(var entry in savedUndo.Reverse())undo.Push(entry);
            if(accept && changed)undo.Push(snapshot);
            else foreach(var entry in savedRedo.Reverse())redo.Push(entry);
            if(!accept)
            {
                Result.Clear(); foreach(var pair in snapshot)Result.Add(pair.Key,pair.Value);
            }
            editSnapshot=null; gestureRecorded=false; compareOriginal=false;
            editorRight.Children.Remove(centerCard); workspace.Children.Add(centerCard);
            editorScreen.Visibility=Visibility.Collapsed; columns.Visibility=Visibility.Visible;
            cancelEdit.Visibility=applyEdit.Visibility=Visibility.Collapsed;
            cancelAll.Visibility=apply.Visibility=Visibility.Visible;
            if(!accept){Populate(searchText);if(list.SelectedValue is string)LoadSelected();}
            UpdateHistory(); QueueThemePreview(); editElementButton.Focus();
        }
        editElementButton.Click+=(_,_)=>OpenEditor();
        applyEdit.Click+=(_,_)=>CloseEditor(true);
        cancelEdit.Click+=(_,_)=>CloseEditor(false);
        list.MouseDoubleClick+=(_,e)=>{if(e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(list,source) is System.Windows.Controls.ListBoxItem){OpenEditor();e.Handled=true;}};
        list.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){OpenEditor();e.Handled=true;}};
        SetWorkshopGroups(false,false);
        search.TextChanged+=(_,_)=>{searchText=search.Text;Populate(searchText);};
        list.SelectionChanged+=(_,_)=>LoadSelected();
        list.SelectedValuePath="Key";
        Populate("");
        list.SelectedIndex=0;
        Closed+=(_,_)=>{previewTimer?.Stop();highlightTimer?.Stop();previewRenderer=null;};
    }
    static readonly Dictionary<string,string> Labels = new()
    {
        ["TopBar"] = "Barre supérieure",
        ["BottomBar"] = "Barre inférieure",
        ["GameListFrameBackgroundBrush"] = "Mes jeux · fond du bandeau et des jaquettes",
        ["SecondaryViewBackground"] = "Fond des pages",
        ["BackgroundMenu"] = "Fond des panneaux",
        ["HeaderMenu"] = "En-tête des panneaux",
        ["OverlayMenu_Mid"] = "Lignes et cartes · fond",
        ["AnikiPillBackgroundBrush"] = "Pastilles · fond",
        ["AnikiPillTextBrush"] = "Pastilles · texte et contour",
        ["MenuBorderBrush"] = "Contour des panneaux",
        ["ButtonPlayColor"] = "Bouton Jouer",
        ["ButtonDetailsColor"] = "Bouton Détails",
        ["FocusGameBorderBrush"] = "Contour du focus",
        ["AnimatedFocusGameBorderBrush"] = "Contour du focus · reflet animé",
        ["CoverFlash_Core"] = "Reflet lumineux des cartes",
        ["ButtonBackgroundNoFocus"] = "Boutons au repos",
        ["ButtonBackgroundFocus"] = "Boutons sélectionnés",
        ["BadgeBackgroundBrush"] = "Compteurs de messages",
        ["ActiveButtonBackgroundBrush"] = "Boutons · fond au focus",
        ["ActiveButtonForegroundBrush"] = "Boutons · texte au focus",
        ["OutgoingMessageBackgroundBrush"] = "Mes bulles de conversation",
        ["TextBrush"] = "Texte principal",
        ["TextAltBrush"] = "Texte secondaire",
        ["TextDetailBrush"] = "Descriptions et informations",
        ["TextHighlightBrush"] = "Textes mis en avant",
        ["ProgressBrush"] = "Progression remplie",
        ["ProgressBackgroundBrush"] = "Fond des barres de progression",
        ["HubBannerBorderBrush"] = "Bannière du profil · contour",
        ["HubCardBorderBrush"] = "Cartes de l’accueil · contour",
        ["HubSuggestedGameBannerBackgroundBrush"] = "Jeu recommandé · fond",
        ["HubAchievementsBackgroundBrush"] = "Succès de l’accueil · fond",

        ["CardNewsBackgroundBrush"] = "Carte d’actualité · fond",
        ["CardNewsBorderBrush"] = "Carte d’actualité · contour",
        ["SuccessMainCardBackground"] = "Carte de succès · fond",
        ["NotificationBackgroundBrush"] = "Notification · fond",
        ["NotificationBorder"] = "Notification · contour",
        ["CinematicOverlayTintBrush"] = "Voile cinématique",
        ["ShadeBackground"] = "Voile sur le fond de la bibliothèque",
        ["ShadeBackgroundDetails"] = "Voile de la fiche de jeu",
        ["ShadeBottom"] = "Assombrissement en bas de page",
        ["GlassMainBrush"] = "Reflets de la navigation",
        ["SocialVoiceVolumeBrush"] = "Volume de la conversation",
        ["SocialVoiceBorderBrush"] = "Conversation vocale · contour",
        ["PageDotsBackgroundBrush"] = "Pages · indicateurs inactifs",
        ["PageDotsFocusBrush"] = "Page active",
        ["AccentBrush"] = "Petits accents décoratifs",
    };
    static string Group(string key)
    {
        if(key is "TopBar" or "BottomBar" or "GameListFrameBackgroundBrush" or "PageDotsBackgroundBrush" or "PageDotsFocusBrush")return "Navigation";
        if (key is "CoverFlash_Core" or "ActiveButtonBackgroundBrush" or "ActiveButtonForegroundBrush") return "Boutons et sélection";
        if(key=="OverlayMenu_Mid")return "Couleur principale";
        if(key is "AnikiPillBackgroundBrush" or "AnikiPillTextBrush")return "Pastilles";
        if(key is "BadgeBackgroundBrush" or "OutgoingMessageBackgroundBrush" or "AccentBrush")return "Social";
        if(key.Contains("Text")||key.Contains("Glyph"))return "Textes et icônes";
        if(key.Contains("TopBar")||key.Contains("BottomBar"))return "Navigation";
        if(key.Contains("Success")||key.Contains("Achievement")||key.Contains("Troph"))return "Succès";
        if(key.Contains("Friends")||key.Contains("Social")||key.Contains("Message"))return "Social";
        if(key.Contains("News"))return "Actualités";
        if(key.Contains("Hub"))return "Accueil";
        if(key.Contains("Progress"))return "Progression";
        if(key.Contains("Menu")||key.Contains("Overlay"))return "Panneaux";
        if(key.Contains("Button")||key.Contains("Focus")||key.Contains("Selection"))return "Boutons et sélection";
        return "Fonds et effets";
    }
    static string Friendly(string key)
    {
        if (Labels.TryGetValue(key, out var label)) return T(label);
        var name=System.Text.RegularExpressions.Regex.Replace(key,"([a-z])([A-Z])","$1 $2").Replace("_"," ");
        foreach(var pair in new[]{("Background","Fond"),("Border","Bordure"),("Brush",""),("Color",""),("Top","Haut"),("Bottom","Bas"),("Left","Gauche"),("Right","Droite"),("Mid","Milieu"),("Focus","Sélection"),("Text","Texte"),("Button","Bouton"),("Menu","Panneau"),("Progress","Progression"),("Light","Clair"),("Dark","Sombre")})
            name=name.Replace(pair.Item1,T(pair.Item2));
        return name.Trim();
    }

    // Retained in exported palettes for older theme versions; hidden from the everyday list.
    static readonly HashSet<string> CompatibilityResources=new(){"SocialVoiceBorderBrush","ButtonPlayColor","ButtonDetailsColor","ShadeBackground","HubAchievementsBackgroundBrush","ShadeBackgroundDetails","HeaderMenu","ButtonBackgroundFocus","HubBannerBorderBrush","SuccessMainCardBackground","ButtonBackgroundNoFocus","CardNewsBackgroundBrush","CardNewsBorderBrush","FriendsBannerBackgroundBrush"};
    void Populate(string search)
    {
        var previous=key;
        var effective = ExpertColorService.Resources(ExpertColorService.Apply(automatic,Result));
        var items=baseline.Where(p=>new[]{"Color","SolidColorBrush","LinearGradientBrush","RadialGradientBrush"}.Contains(p.Value.Name.LocalName)
            && (Labels.ContainsKey(p.Key) && !CompatibilityResources.Contains(p.Key))
            && (selectedZone=="Toutes les zones" || Group(p.Key)==selectedZone)
            && (Friendly(p.Key).Contains(search,StringComparison.OrdinalIgnoreCase)||p.Key.Contains(search,StringComparison.OrdinalIgnoreCase)||ColorPackWindow.ResourceUsage(p.Key).Contains(search,StringComparison.OrdinalIgnoreCase)))
            .OrderBy(p=>Group(p.Key)!="Couleur principale").ThenBy(p=>T(Group(p.Key))).ThenBy(p=>Friendly(p.Key))
            .Select(p=>new ResourceEntry{Key=p.Key,Group=T(Group(p.Key)),Label=Friendly(p.Key), Swatch=ResourceBrush(effective,p.Key), Modified=Result.ContainsKey(p.Key)||recent.Contains(p.Key)?Visibility.Visible:Visibility.Collapsed, MarkerBrush=Result.ContainsKey(p.Key)?Accent:Muted}).ToList();
        swatchMarkup.Clear();
        var view=new ListCollectionView(items);view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ResourceEntry.Group)));
        list.ItemsSource=view;
        if(items.Count>0) list.SelectedValue=items.Any(x=>x.Key==previous)?previous:items[0].Key;
        else
        {
            key=null;edited=null;selectedStop=null;stopTrack=null;gradientRamp=null;stopChips=null;recommendedScene=null;ClearWorkshopFields();SetWorkshopGroups(false,false);usage.Text="";opacityHint.Visibility=Visibility.Collapsed;sample.Background=originalSample.Background=Brushes.Transparent;info.Text=T("Aucun élément trouvé");error.Text="";
            solidButton.IsEnabled=gradientButton.IsEnabled=resetButton.IsEnabled=false;addColorButton.Visibility=Visibility.Collapsed;
            previewNotice.Text=T("Aucun élément trouvé");locateButton.IsEnabled=false;
        }
    }
    static Brush ResourceBrush(Dictionary<string,XElement> resources, string resource)
    {
        try
        {
            var element=ExpertColorService.Resolve(resources[resource],resources);
            element.Attribute(X+"Key")?.Remove();
            // Very transparent by nature: its swatch shows the plain colour
            if(resource=="CoverFlash_Core"){var light=(Color)ColorConverter.ConvertFromString(element.Value);light.A=255;return new SolidColorBrush(light);}
            return element.Name.LocalName=="Color" ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(element.Value)) : (Brush)XamlReader.Parse(element.ToString());
        }
        catch { return Brushes.Transparent; }
    }
    void UpdateEntry()
    {
        if(list.SelectedItem is ResourceEntry entry)
        {
            entry.Modified=Result.ContainsKey(entry.Key)||recent.Contains(entry.Key)?Visibility.Visible:Visibility.Collapsed;
            entry.MarkerBrush=Result.ContainsKey(entry.Key)?Accent:Muted;
            swatchMarkup.Remove(entry.Key);
            if(edited!=null) entry.Swatch=ResourceBrush(new Dictionary<string,XElement>{{entry.Key,edited}},entry.Key);
        }
    }
    void RefreshSwatches(string xaml)
    {
        var resources=ExpertColorService.Resources(xaml);
        foreach(var entry in list.Items.OfType<ResourceEntry>())
        {
            if(!resources.TryGetValue(entry.Key,out var value))continue;
            var resolved=ExpertColorService.Resolve(value,resources);
            var markup=resolved.ToString(SaveOptions.DisableFormatting);
            if(swatchMarkup.TryGetValue(entry.Key,out var old)&&old==markup)continue;
            swatchMarkup[entry.Key]=markup;
            entry.Swatch=ResourceBrush(resources,entry.Key);
            entry.Modified=Result.ContainsKey(entry.Key)||recent.Contains(entry.Key)?Visibility.Visible:Visibility.Collapsed;
            entry.MarkerBrush=Result.ContainsKey(entry.Key)?Accent:Muted;
        }
    }
    void ShowFullscreen()
    {
        if(themeImage.Source==null)return;
        var view=new Window { Owner=this, WindowStyle=System.Windows.WindowStyle.None, WindowState=System.Windows.WindowState.Maximized,
            ResizeMode=System.Windows.ResizeMode.NoResize, Background=Brushes.Black, ShowInTaskbar=false };
        view.Content=new Image { Source=themeImage.Source, Stretch=Stretch.Uniform };
        view.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)view.Close();};
        view.MouseLeftButtonUp+=(_,_)=>view.Close();
        view.ShowDialog();
    }
    void BeginHighlight()
    {
        highlightUntil=DateTime.UtcNow.AddSeconds(1.8);
        highlightTimer ??= new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1.8)};
        highlightTimer.Stop();highlightTimer.Tick-=EndHighlight;highlightTimer.Tick+=EndHighlight;highlightTimer.Start();
    }
    void EndHighlight(object? sender,EventArgs args){highlightTimer?.Stop();highlightUntil=DateTime.MinValue;QueueThemePreview();}
    void LoadSelected()
    {
        if(list.SelectedValue is not string selected)return;
        if(key!=selected) workshopScroll.ScrollToTop();
        key=selected;
        selectedStop=null;
        var xaml=ExpertColorService.Apply(automatic,Result);
        var all=ExpertColorService.Resources(xaml);
        edited=ExpertColorService.Resolve(all[key],all);
        originalSample.Background=ResourceBrush(ExpertColorService.Resources(ExpertColorService.Apply(automatic,originalOverrides)),key);
        previewRenderer ??= new ColorPackWindow(true);
        recommendedScene=previewRenderer.FindExpertResourceScene(xaml,key,SceneFor(key));
        activeScene = recommendedScene ?? SceneFor(key);
        UpdateEntry();BeginHighlight();
        BuildFields();
        list.ScrollIntoView(list.SelectedItem);
        QueueThemePreview();
    }
    void ConvertBrush(bool gradient)
    {
        if(edited==null||key==null||edited.Name.LocalName=="Color"||ColorOnly(key)||edited.Elements().Any(e=>e.Name.LocalName!="GradientStop")||(string?)edited.Attribute("MappingMode")=="Absolute")return;
        if(gradient == edited.Name.LocalName.EndsWith("GradientBrush")) return;
        var previous=edited;
        var stops=previous.Elements().Where(e=>e.Name.LocalName=="GradientStop").ToArray();
        var color=(string?)previous.Attribute("Color") ?? (string?)stops.FirstOrDefault()?.Attribute("Color") ?? "#FFFFFFFF";
        edited=new XElement(P+(gradient?"LinearGradientBrush":"SolidColorBrush"),new XAttribute(X+"Key",key));
        if(previous.Attribute("Opacity") is XAttribute opacity) edited.Add(new XAttribute(opacity));
        if(gradient){edited.SetAttributeValue("StartPoint","0,0");edited.SetAttributeValue("EndPoint","0,1");edited.Add(new XElement(P+"GradientStop",new XAttribute("Color",color),new XAttribute("Offset","0")),new XElement(P+"GradientStop",new XAttribute("Color",color),new XAttribute("Offset","1")));}
        else edited.SetAttributeValue("Color",color);
        selectedStop=null;
        BuildFields();Save();
    }
    void Field(string label,string value,Action<string> set,bool color=false)
    {
        var row=new DockPanel{Margin=new Thickness(0,3,0,3)};
        var caption=new TextBlock{Text=T(label),Width=135,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(caption);
        var box=new TextBox{Text=value,MinWidth=145};
        if(color){
            var pick=new Button{Content=T("Choisir…"),Margin=new Thickness(6,0,0,0)};
            DockPanel.SetDock(pick,Dock.Right);row.Children.Add(pick);
            pick.Click+=(_,_)=>{using var dialog=new System.Windows.Forms.ColorDialog{FullOpen=true};try{var c=(Color)ColorConverter.ConvertFromString(box.Text);dialog.Color=System.Drawing.Color.FromArgb(c.R,c.G,c.B);}catch{}if(dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK){var c=dialog.Color;var alpha=box.Text.Length==9?box.Text.Substring(1,2):"FF";box.Text=$"#{alpha}{c.R:X2}{c.G:X2}{c.B:X2}";}};
        }
        row.Children.Add(box);fields.Children.Add(row);
        box.TextChanged+=(_,_)=>{set(box.Text);Save();};
    }
    void Percent(string label,double current,Action<double> update, StackPanel? destination=null)
    {
        var row=new Grid{Margin=new Thickness(0,2,0,3)};
        row.ColumnDefinitions.Add(new()); row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        row.RowDefinitions.Add(new(){Height=GridLength.Auto}); row.RowDefinitions.Add(new(){Height=GridLength.Auto});
        row.Children.Add(new TextBlock{Text=T(label),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
        var slider=new System.Windows.Controls.Slider{Foreground=Accent,Minimum=0,Maximum=100,Value=current*100,TickFrequency=1,IsSnapToTickEnabled=true,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,12,0)};
        Grid.SetRow(slider,1);Grid.SetColumnSpan(slider,2);row.Children.Add(slider);
        var number=new TextBlock{Text=$"{current*100:0} %",VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(number,1);row.Children.Add(number);
        slider.ValueChanged+=(_,_)=>{number.Text=$"{slider.Value:0} %";update(slider.Value/100);Save();};(destination??fields).Children.Add(row);
    }
    void ColorChoice(string label,string value,Action<string> update)
    {
        colorFields.Children.Add(new TextBlock{Text=T(label),FontSize=14,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,0)});
        Color color;
        try{color=(Color)ColorConverter.ConvertFromString(value);}catch{color=Colors.White;}
        var picker=new ColorStudioControl(color,!ColorOnly(key),fields,edited?.Name.LocalName.EndsWith("GradientBrush")==true&&!ColorOnly(key)?120:170,expertButtons:true);
        var owner=edited;
        picker.ColorChanged+=c=>{if(loading||!ReferenceEquals(owner,edited))return;update(c.ToString());Save();};
        colorFields.Children.Add(picker);
    }
    static double StopOffset(XElement stop)=>double.Parse((string?)stop.Attribute("Offset")??"0",CultureInfo.InvariantCulture);
    void AddGradientStop()
    {
        if(edited==null || !edited.Name.LocalName.EndsWith("GradientBrush") || ColorOnly(key)) return;
        var stops=edited.Elements().Where(e=>e.Name.LocalName=="GradientStop").OrderBy(StopOffset).ToArray();
        if(stops.Length<2) return;
        int index=0;
        for(int i=1;i<stops.Length-1;i++)
            if(StopOffset(stops[i+1])-StopOffset(stops[i])>StopOffset(stops[index+1])-StopOffset(stops[index])) index=i;
        var left=stops[index]; var right=stops[index+1];
        var c1=(Color)ColorConverter.ConvertFromString((string)left.Attribute("Color")!);
        var c2=(Color)ColorConverter.ConvertFromString((string)right.Attribute("Color")!);
        byte Mid(byte a, byte b)=>(byte)Math.Round((a+b)/2d);
        var color=Color.FromArgb(Mid(c1.A,c2.A),Mid(c1.R,c2.R),Mid(c1.G,c2.G),Mid(c1.B,c2.B));
        selectedStop=new XElement(P+"GradientStop",new XAttribute("Color",color.ToString()),new XAttribute("Offset",((StopOffset(left)+StopOffset(right))/2).ToString(CultureInfo.InvariantCulture)));
        left.AddAfterSelf(selectedStop); BuildFields(); Save();
    }
    void GradientStrip(XElement[] stops)
    {
        gradientFields.Children.Add(new TextBlock{Text=ColorOnly(key)?AnikiVisualPackCreator.Localization.LocalizationService.Get("ExpertShadeColorOnly"):T("Déplacez les repères pour répartir les couleurs. Cliquez sur une pastille pour la modifier."),Foreground=Muted,FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,1,0,3)});
        var track=new Canvas{Height=49,Margin=new Thickness(2,0,2,1)};stopTrack=track;
        gradientFields.Children.Add(track);
        void Render()
        {
            track.Children.Clear();
            var width=Math.Max(28,track.ActualWidth);
            gradientRamp=new Border{Height=16,Width=Math.Max(1,width-28),CornerRadius=new CornerRadius(4)};
            var rampFrame=TransparencySample(gradientRamp); Canvas.SetLeft(rampFrame,14);
            track.Children.Add(rampFrame);
            // Lanes are visual only: close or coincident stops retain their exact offsets.
            var laneEnds=new List<double>();
            foreach(var stop in stops.OrderBy(StopOffset))
            {
                int number=Array.IndexOf(stops,stop)+1;
                double x=14+StopOffset(stop)*Math.Max(1,width-28);
                int lane=laneEnds.FindIndex(last=>x-last>=28);
                if(lane<0){lane=laneEnds.Count;laneEnds.Add(x);}else laneEnds[lane]=x;
                var thumb=new System.Windows.Controls.Primitives.Thumb{Width=24,Height=24,Tag=stop,Cursor=ColorOnly(key)?System.Windows.Input.Cursors.Hand:System.Windows.Input.Cursors.SizeWE,Focusable=true,

                    Template=(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Thumb'><Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='2' CornerRadius='7'><Border Background='#B3111111' CornerRadius='4' Margin='3'><TextBlock Text='"+number+"' Foreground='White' FontSize='11' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></Border></ControlTemplate>"),
                    BorderBrush=ReferenceEquals(stop,selectedStop)?Accent:Brushes.LightSlateGray};
                Canvas.SetTop(thumb,20+lane*26);
                var line=new System.Windows.Shapes.Line{Tag=thumb,Y1=16,Y2=20+lane*26,Stroke=ReferenceEquals(stop,selectedStop)?Accent:Brushes.SlateGray,StrokeThickness=1,IsHitTestVisible=false};
                track.Children.Add(line);track.Children.Add(thumb);
                thumb.DragStarted+=(_,_)=>{selectedStop=stop;foreach(var other in track.Children.OfType<System.Windows.Controls.Primitives.Thumb>())other.BorderBrush=ReferenceEquals(other,thumb)?Accent:Brushes.LightSlateGray;};
                thumb.DragDelta+=(_,e)=>{if(ColorOnly(key))return;stop.SetAttributeValue("Offset",Math.Clamp(StopOffset(stop)+e.HorizontalChange/Math.Max(1,track.ActualWidth-28),0,1).ToString(CultureInfo.InvariantCulture));Save();};
                thumb.DragCompleted+=(_,_)=>BuildFields();
                thumb.KeyDown+=(_,e)=>{
                    if(ColorOnly(key))return;
                    if(e.Key is not (System.Windows.Input.Key.Left or System.Windows.Input.Key.Right))return;
                    selectedStop=stop;double step=(System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)?.1:.01)*(e.Key==System.Windows.Input.Key.Left?-1:1);
                    stop.SetAttributeValue("Offset",Math.Clamp(StopOffset(stop)+step,0,1).ToString(CultureInfo.InvariantCulture));Save();e.Handled=true;
                };
                
            }
            track.Height=20+Math.Max(1,laneEnds.Count)*26;
            UpdateStrip();
        }
        track.SizeChanged+=(_,e)=>{if(e.WidthChanged)Render();};Render();
        var chips=new WrapPanel{Margin=new Thickness(0,0,0,4)};stopChips=chips;
        foreach(var stop in stops)
        {
            var color=(Color)ColorConverter.ConvertFromString((string?)stop.Attribute("Color")??"#FFFFFFFF");
            var label=new StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal};
            label.Children.Add(new Border{Width=18,Height=18,CornerRadius=new CornerRadius(9),Background=new SolidColorBrush(color),BorderBrush=Brushes.SlateGray,BorderThickness=new Thickness(1),Margin=new Thickness(0,0,7,0)});
            label.Children.Add(new TextBlock{Text=$"{Array.IndexOf(stops,stop)+1} · {StopOffset(stop)*100:0} %",VerticalAlignment=VerticalAlignment.Center});
            var chip=new Button{Tag=stop,Content=label,Padding=new Thickness(6,3,6,3),Margin=new Thickness(0,0,4,3),Style=(Style)FindResource(ReferenceEquals(stop,selectedStop)?"ExpertSelectedStopButton":"ExpertStopButton")};
            chip.Click+=(_,_)=>{selectedStop=stop;BuildFields();};chips.Children.Add(chip);
        }
        gradientFields.Children.Add(chips);
    }
    void UpdateStrip()
    {
        if(stopTrack==null||edited==null)return;
        try{
            var stops=edited.Elements().Where(e=>e.Name.LocalName=="GradientStop").ToArray();
            var gradient=new LinearGradientBrush{StartPoint=new Point(0,0.5),EndPoint=new Point(1,0.5)};
            foreach(var stop in stops)gradient.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString((string)stop.Attribute("Color")!),StopOffset(stop)));
            if(gradientRamp!=null)gradientRamp.Background=gradient;
            if(stopChips!=null)foreach(var button in stopChips.Children.OfType<Button>())
                if(button.Tag is XElement point&&button.Content is StackPanel content){
                    ((Border)content.Children[0]).Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString((string)point.Attribute("Color")!));
                    ((TextBlock)content.Children[1]).Text=$"{Array.IndexOf(stops,point)+1} · {StopOffset(point)*100:0} %";
                }
            foreach(var thumb in stopTrack.Children.OfType<System.Windows.Controls.Primitives.Thumb>())if(thumb.Tag is XElement stop){
                thumb.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString((string)stop.Attribute("Color")!));
                double x=14+StopOffset(stop)*Math.Max(0,stopTrack.ActualWidth-28);
                Canvas.SetLeft(thumb,x-thumb.Width/2);
                foreach(var line in stopTrack.Children.OfType<System.Windows.Shapes.Line>().Where(l=>ReferenceEquals(l.Tag,thumb)))line.X1=line.X2=x;
            }
        }catch(FormatException){}
    }
    static Point ParsePoint(string? text, Point fallback)
    {
        try { var values=text!.Split(','); return new Point(double.Parse(values[0],CultureInfo.InvariantCulture),double.Parse(values[1],CultureInfo.InvariantCulture)); }
        catch { return fallback; }
    }
    static string PointText(Point point)=>FormattableString.Invariant($"{point.X:0.######},{point.Y:0.######}");
    void GradientGeometry()
    {
        if(edited==null || key==null) return;
        var brush=edited;
        bool radial=brush.Name.LocalName=="RadialGradientBrush";
        var type=new System.Windows.Controls.ComboBox { ItemsSource=new[]{Loc.Get("ExpertStudioLinear"),Loc.Get("ExpertStudioRadial")}, SelectedIndex=radial?1:0, Margin=new Thickness(0,0,0,5),
            IsEnabled=!brush.Elements().Any(e=>e.Name.LocalName!="GradientStop") && (string?)brush.Attribute("MappingMode")!="Absolute" };
        type.SelectionChanged+=(_,_)=>{
            if(loading || type.SelectedIndex<0) return;
            bool toRadial=type.SelectedIndex==1;
            if(toRadial==radial) return;
            var replacement=new XElement(P+(toRadial?"RadialGradientBrush":"LinearGradientBrush"),new XAttribute(X+"Key",key));
            foreach(var attr in brush.Attributes().Where(a=>a.Name.LocalName is "Opacity" or "MappingMode"))replacement.Add(new XAttribute(attr));
            foreach(var stop in brush.Elements().Where(e=>e.Name.LocalName=="GradientStop"))replacement.Add(new XElement(stop));
            if(!toRadial){replacement.SetAttributeValue("StartPoint","0,0.5");replacement.SetAttributeValue("EndPoint","1,0.5");}
            else {replacement.SetAttributeValue("Center","0.5,0.5");replacement.SetAttributeValue("GradientOrigin","0.5,0.5");replacement.SetAttributeValue("RadiusX","0.5");replacement.SetAttributeValue("RadiusY","0.5");}
            edited=replacement; selectedStop=null; BuildFields(); Save();
        };
        gradientFields.Children.Add(type);
        if((string?)brush.Attribute("MappingMode")=="Absolute") return;
        if(radial)
        {
            Percent(Loc.Get("ExpertStudioRadiusX"),double.Parse((string?)brush.Attribute("RadiusX")??"0.5",CultureInfo.InvariantCulture),v=>brush.SetAttributeValue("RadiusX",v.ToString(CultureInfo.InvariantCulture)),gradientFields);
            Percent(Loc.Get("ExpertStudioRadiusY"),double.Parse((string?)brush.Attribute("RadiusY")??"0.5",CultureInfo.InvariantCulture),v=>brush.SetAttributeValue("RadiusY",v.ToString(CultureInfo.InvariantCulture)),gradientFields);
            return;
        }
        var start=ParsePoint((string?)brush.Attribute("StartPoint"),new Point(0,0));
        var end=ParsePoint((string?)brush.Attribute("EndPoint"),new Point(1,1));
        var angle=(Math.Atan2(end.Y-start.Y,end.X-start.X)*180/Math.PI+360)%360;
        var heading=new DockPanel{Margin=new Thickness(0,3,0,0)};
        var number=new TextBlock{Text=$"{angle:0}°",Foreground=Accent}; DockPanel.SetDock(number,Dock.Right);heading.Children.Add(number);
        heading.Children.Add(new TextBlock{Text=Loc.Get("ExpertStudioAngle")}); gradientFields.Children.Add(heading);
        var slider=new System.Windows.Controls.Slider{Minimum=0,Maximum=360,Value=angle,TickFrequency=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true};
        var dial=new Grid { Width=34, Height=34 };
        dial.Children.Add(new System.Windows.Shapes.Ellipse { Fill=ThemeBrush("FieldBrush"), Stroke=ThemeBrush("BorderBrush"), StrokeThickness=1 });
        var arrow=new System.Windows.Shapes.Path { Data=Geometry.Parse("M 7,17 L 27,17 M 21,11 L 27,17 L 21,23"), Stroke=Accent, StrokeThickness=1.6 };
        var rotation=new RotateTransform(angle,17,17); arrow.RenderTransform=rotation; dial.Children.Add(arrow);
        slider.ValueChanged+=(_,_)=>{
            rotation.Angle=slider.Value;
            number.Text=$"{slider.Value:0}°";
            var radians=slider.Value*Math.PI/180; var dx=Math.Cos(radians);var dy=Math.Sin(radians);var scale=.5/Math.Max(Math.Abs(dx),Math.Abs(dy));
            brush.SetAttributeValue("StartPoint",PointText(new Point(.5-dx*scale,.5-dy*scale)));
            brush.SetAttributeValue("EndPoint",PointText(new Point(.5+dx*scale,.5+dy*scale))); Save();
        };
        var dialView=new Viewbox { Width=28, Height=28, Margin=new Thickness(5,0,0,0), Child=dial };
        var angleRow=new DockPanel(); DockPanel.SetDock(dialView,Dock.Right); angleRow.Children.Add(dialView); angleRow.Children.Add(slider);
        gradientFields.Children.Add(angleRow);
    }
    void ClearWorkshopFields()
    {
        fields.Children.Clear(); gradientFields.Children.Clear(); colorFields.Children.Clear(); precisionFields.Children.Clear();
    }
    void SetWorkshopGroups(bool hasElement, bool showGradient)
    {
        editElementButton.IsEnabled=hasElement;
        gradientGroup.Visibility=showGradient?Visibility.Visible:Visibility.Collapsed;
        colorGroup.Visibility=propertiesGroup.Visibility=hasElement?Visibility.Visible:Visibility.Collapsed;
        workshopHasGradient=showGradient;
        ArrangeWorkshopTools();
    }
    void BuildFields()
    {
        if(edited==null||key==null)return;
        loading=true;stopTrack=null;gradientRamp=null;stopChips=null;ClearWorkshopFields();error.Text="";
        info.FontSize=16;info.FontWeight=FontWeights.SemiBold;
        info.Text=Friendly(key)+(Result.ContainsKey(key)?" · "+T("Personnalisé"):"");
        usage.Text=ColorPackWindow.ResourceUsage(key);
        var isGradient=edited.Name.LocalName.EndsWith("GradientBrush");
        SetWorkshopGroups(true,isGradient&&!ColorOnly(key));
        addColorButton.Visibility=isGradient&&!ColorOnly(key)?Visibility.Visible:Visibility.Collapsed;
        solidButton.IsEnabled=gradientButton.IsEnabled=edited.Name.LocalName!="Color"&&!ColorOnly(key)&&!edited.Elements().Any(e=>e.Name.LocalName!="GradientStop")&&(string?)edited.Attribute("MappingMode")!="Absolute";
        resetButton.IsEnabled=Result.ContainsKey(key);
        solidButton.Style=(Style)FindResource(!isGradient?"ExpertSelectedTab":"ExpertTabButton");
        gradientButton.Style=(Style)FindResource(isGradient?"ExpertSelectedTab":"ExpertTabButton");
        solidButton.Visibility=gradientButton.Visibility=ColorOnly(key)?Visibility.Collapsed:Visibility.Visible;
        if(ColorOnly(key))
        {
            var attributes=edited.DescendantsAndSelf().Attributes("Color").ToArray();
            var colors=attributes.Select(a=>(Color)ColorConverter.ConvertFromString(a.Value)).ToArray();
            var representative=colors.Length>0?colors.OrderByDescending(c=>c.A).First():(Color)ColorConverter.ConvertFromString(edited.Value);
            ColorChoice("Couleur",representative.ToString(),value=>
            {
                var chosen=(Color)ColorConverter.ConvertFromString(value);
                if(attributes.Length==0){var old=(Color)ColorConverter.ConvertFromString(edited.Value);edited.Value=Color.FromArgb(old.A,chosen.R,chosen.G,chosen.B).ToString();}
                for(int i=0;i<attributes.Length;i++)attributes[i].Value=Color.FromArgb(colors[i].A,chosen.R,chosen.G,chosen.B).ToString();
            });
            fields.Children.Add(new TextBlock{Text=AnikiVisualPackCreator.Localization.LocalizationService.Get("ExpertShadeColorOnly"),TextWrapping=TextWrapping.Wrap,Foreground=Muted,Margin=new Thickness(0,8,0,8)});
            loading=false;Preview();return;
        }
        if(edited.Name.LocalName=="Color")ColorChoice("Couleur",edited.Value,v=>edited.Value=v);
        else if(edited.Name.LocalName=="SolidColorBrush")ColorChoice("Couleur",(string?)edited.Attribute("Color")??"#FFFFFFFF",v=>edited.SetAttributeValue("Color",v));
        else
        {
            if(!ColorOnly(key)) GradientGeometry();
            var stops=edited.Elements().Where(e=>e.Name.LocalName=="GradientStop").ToArray();
            if(selectedStop==null||!stops.Contains(selectedStop))selectedStop=stops.First();
            GradientStrip(stops);
            var active=selectedStop;
            if(!ColorOnly(key))Percent("Position",double.Parse((string?)active.Attribute("Offset")??"0",CultureInfo.InvariantCulture),v=>active.SetAttributeValue("Offset",v.ToString(CultureInfo.InvariantCulture)));
            ColorChoice("Couleur sélectionnée",(string?)active.Attribute("Color")??"#FFFFFFFF",v=>active.SetAttributeValue("Color",v));
            var remove=new Button{Content=T("Retirer la couleur sélectionnée"),IsEnabled=stops.Length>2&&!ColorOnly(key),HorizontalAlignment=System.Windows.HorizontalAlignment.Left,Margin=new Thickness(0,1,0,2),Padding=new Thickness(7,3,7,3)};
            remove.Style=(Style)FindResource("ExpertDangerButton");
            SetButtonIcon(remove,"M 3,6 H 21 M 9,6 V 3 H 15 V 6 M 5,6 L 6,21 H 18 L 19,6 M 10,10 V 17 M 14,10 V 17",T("Retirer la couleur sélectionnée"));
            remove.Click+=(_,_)=>{active.Remove();selectedStop=null;BuildFields();Save();};gradientFields.Children.Add(remove);

        }
        if(!ColorOnly(key)&&edited.Name.LocalName!="Color")Percent("Opacité de l’ensemble",double.Parse((string?)edited.Attribute("Opacity")??"1",CultureInfo.InvariantCulture),v=>edited.SetAttributeValue("Opacity",v.ToString(CultureInfo.InvariantCulture)));
        
        if(ColorOnly(key))fields.Children.Add(new TextBlock{Text=AnikiVisualPackCreator.Localization.LocalizationService.Get("ExpertShadeColorOnly"),TextWrapping=TextWrapping.Wrap,Foreground=Muted,Margin=new Thickness(0,8,0,8)});
        var technical=new Expander{Header=T("Réglages de précision · codes et coordonnées"),Margin=new Thickness(0,5,0,3)};
        var details=new StackPanel();technical.Content=details;precisionFields.Children.Add(technical);
        details.Children.Add(new TextBlock{Text=T("Ressource : ")+key,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)});
        foreach(var e in edited.DescendantsAndSelf())
        {
            var attributes=e.Attributes().Where(a=>new[]{"Color","StartPoint","EndPoint","Center","GradientOrigin","RadiusX","RadiusY"}.Contains(a.Name.LocalName)).ToArray();
            foreach(var attr in attributes)
            {
                var box=new TextBox{Text=attr.Value,Margin=new Thickness(0,3,0,3),IsReadOnly=ColorOnly(key)};
                var owner=edited;
                void CommitTechnical()
                {
                    if(loading || !ReferenceEquals(owner,edited) || box.Text==attr.Value) return;
                    var previous=attr.Value; attr.Value=box.Text;
                    try { ExpertColorService.Validate(baseline[key!],owner!,key!); Save(); }
                    catch { attr.Value=previous; box.Text=previous; }
                }
                box.LostKeyboardFocus+=(_,_)=>CommitTechnical();
                box.KeyDown+=(_,args)=>{if(args.Key==Key.Enter){CommitTechnical();args.Handled=true;}};
                details.Children.Add(new TextBlock{Text=attr.Name.LocalName,Foreground=Muted,FontSize=11});details.Children.Add(box);
            }
        }
        loading=false;Preview();
    }
    static string SceneFor(string resource)=>resource switch
    {
        "TextBrush" or "TextDetailBrush" or "TextHighlightBrush" => "Profil",
        "TextAltBrush" => "Fiche de jeu",
        "NotificationBackgroundBrush" or "NotificationBorder" or "CinematicOverlayTintBrush" or
        "ShadeBackground" or "ShadeBottom" or "GlassMainBrush" or "AccentBrush" or "CoverFlash_Core" => "Mes jeux",
        "GameListFrameBackgroundBrush" => "Mes jeux bandeau",
        "AnikiPillBackgroundBrush" or "AnikiPillTextBrush" => "Packs",
        "BadgeBackgroundBrush" => "Social",
        "HubSuggestedGameBannerBackgroundBrush" => "Accueil",
        "HubAchievementsBackgroundBrush" or "OverlayMenu_Mid" => "Profil",
        "OutgoingMessageBackgroundBrush" => "Messages",
        "SocialVoiceVolumeBrush" or "SocialVoiceBorderBrush" => "Vocal",
        "ActiveButtonBackgroundBrush" or "ActiveButtonForegroundBrush" => "Fiche de jeu",
        "ButtonBackgroundFocus" or "ButtonPlayColor" or "ButtonDetailsColor" or "ShadeBackgroundDetails" or "ProgressBrush" or "ProgressBackgroundBrush" => "Fiche de jeu",
        "HubCardBorderBrush" => "Accueil",
        "BackgroundMenu" or "MenuBorderBrush" => "Panneaux",
        "SecondaryViewBackground" => "Réglages",
        "BottomBar" or "PageDotsBackgroundBrush" or "PageDotsFocusBrush" => "Store",
        _ => "Mes jeux"
    };
    static bool ColorOnly(string? resource)=>resource is "ShadeBackground" or "ShadeBackgroundDetails" or "ShadeBottom" or "CinematicOverlayTintBrush" or "OverlayMenu_Mid";
    void QueueThemePreview()
    {
        syncingScene=true;
        sceneSelector.SelectedIndex=Array.IndexOf(CurrentColorPreviewScenes.Ids,activeScene);
        syncingScene=false;
        beforeButton.Style=(Style)FindResource(compareOriginal?"ExpertSelectedTab":"ExpertTabButton");
        afterButton.Style=(Style)FindResource(compareOriginal?"ExpertTabButton":"ExpertSelectedTab");
        customizationCount.Text="  "+string.Format(CultureInfo.CurrentCulture,Loc.Get(Result.Count==1?"ExpertStudioCountOne":"ExpertStudioCountMany"),Result.Count);
        previewTimer ??= new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(80) };
        previewTimer.Stop();
        previewTimer.Tick -= RenderThemePreview;
        previewTimer.Tick += RenderThemePreview;
        previewTimer.Start();
    }
    void RenderThemePreview(object? sender,EventArgs e)
    {
        previewTimer?.Stop();
        try
        {
            previewRenderer ??= new ColorPackWindow(true);
            var xaml=ExpertColorService.Apply(automatic,compareOriginal?originalOverrides:Result);
            if(!compareOriginal)RefreshSwatches(xaml);
            recommendedScene=key==null?null:previewRenderer.FindExpertResourceScene(xaml,key,SceneFor(key));
            var represented=key!=null&&previewRenderer.HasExpertResourceInScene(xaml,key,activeScene);
            themeImage.Source=previewRenderer.RenderExpertScene(xaml,activeScene,key,!compareOriginal&&DateTime.UtcNow<highlightUntil);
            previewNotice.Text=represented?T("Cet élément est visible dans cet aperçu."):recommendedScene!=null?T("Pour voir cet élément, ouvrez l’aperçu {0}.",CurrentColorPreviewScenes.Label(recommendedScene)):Loc.Get("ExpertStudioNotRepresented");
            locateButton.Content=T(represented?"Repérer l’élément":"Voir l’élément");locateButton.IsEnabled=recommendedScene!=null;
            sceneCaption.Text=(compareOriginal?T("AVANT · "):T("APERÇU EN DIRECT · "))+CurrentColorPreviewScenes.Label(activeScene)+"\n"+(key==null?"":Friendly(key));
        }
        catch(Exception ex){error.Text=T("Aperçu indisponible : ")+ex.Message;}
    }
    void Preview()
    {
        if(edited==null)return;
        UpdateStrip();
        try{
            var copy=new XElement(edited);copy.Attribute(X+"Key")?.Remove();
            sample.Background=edited.Name.LocalName=="Color"?new SolidColorBrush((Color)ColorConverter.ConvertFromString(edited.Value)):(Brush)XamlReader.Parse(copy.ToString());
            var brush=sample.Background;
            var alpha=brush is SolidColorBrush solid?solid.Color.A/255d:brush is GradientBrush gradient?gradient.GradientStops.Max(stop=>stop.Color.A)/255d:1;
            opacityHint.Text=AnikiVisualPackCreator.Localization.LocalizationService.Get("ExpertLowOpacityHint");
            opacityHint.Visibility=!ColorOnly(key)&&key!="CoverFlash_Core"&&alpha*brush.Opacity<.25?Visibility.Visible:Visibility.Collapsed;
        }catch{}
    }
    void Save()
    {
        if(loading||edited==null||key==null)return;
        try {ExpertColorService.Validate(baseline[key],edited,key);
            var markup=edited.ToString();
            if(!Result.TryGetValue(key,out var existing))
            {
                var resources=ExpertColorService.Resources(ExpertColorService.Apply(automatic,Result));
                existing=ExpertColorService.Resolve(resources[key],resources).ToString();
            }
            if(existing!=markup)
            {
                RecordChange(); Result[key]=markup;
            }
            compareOriginal=false;highlightUntil=DateTime.MinValue;highlightTimer?.Stop();error.Text="";info.Text=Friendly(key)+(Result.ContainsKey(key)?" · "+T("Personnalisé"):"");resetButton.IsEnabled=Result.ContainsKey(key);UpdateEntry();Preview();QueueThemePreview();}
        catch(Exception ex){error.Text=ex.Message;resetButton.IsEnabled=true;}
    }
}




