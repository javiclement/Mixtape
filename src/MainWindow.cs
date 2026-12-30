using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace YTDLPPortable
{
    public class MainWindow : Window
    {
        private readonly YtDlpService _service = new YtDlpService();
        private readonly MetadataService _metadataService = new MetadataService();
        private AppConfig _config;
        private string _outputDirectory;
        private string _lastAlbumFolder;
        private string _installedVersion;
        private UpdateCheckResult _pendingUpdate;
        private AlbumInfo _currentAlbum;
        private CancellationTokenSource _detectCts;
        private CancellationTokenSource _downloadCts;
        private CancellationTokenSource _updateCts;
        private CancellationTokenSource _ffmpegCts;
        private CancellationTokenSource _denoCts;
        private bool _isDetecting;
        private bool _isDownloading;
        private bool _isUpdating;
        private bool _isDownloadingFfmpeg;
        private bool _isDownloadingDeno;

        // UI Elements
        private Border _rootBorder;
        private Button _versionPillButton;
        private TextBlock _versionPillText;
        private Ellipse _ffmpegDot;
        private TextBlock _ffmpegText;
        private Button _btnMaximize;
        private TextBlock _maximizeGlyph;

        private Border _updateBanner;
        private TextBlock _updateBannerTitle;
        private TextBlock _updateBannerSubtitle;
        private ProgressBar _updateProgressBar;
        private Button _btnApplyUpdate;
        private Button _btnDismissUpdate;

        private TextBox _urlBox;
        private TextBlock _urlPlaceholder;
        private Button _btnClearUrl;
        private Button _btnPaste;
        private Button _btnDetect;
        private TextBlock _btnDetectText;
        private TextBlock _outputDirText;
        private CheckBox _chkNormalizeTags;
        private CheckBox _chkAutoMove;
        private TextBox _autoMoveDirBox;
        private TextBlock _autoMovePlaceholder;
        private Button _btnBrowseAutoMove;

        private Grid _emptyStateView;
        private Grid _loadingStateView;
        private TextBlock _loadingStateText;
        private Grid _albumContentView;

        private ImageBrush _coverBrush;
        private Border _coverResBadge;
        private TextBlock _coverResText;
        private TextBlock _albumKindText;
        private Border _albumYearBadge;
        private TextBlock _albumYearText;
        private TextBlock _albumTitleText;
        private TextBlock _albumArtistText;
        private TextBlock _albumSummaryText;

        private Button _btnDownload;
        private TextBlock _btnDownloadText;
        private System.Windows.Shapes.Path _btnDownloadIcon;
        private Button _btnOpenAlbumFolder;

        private ItemsControl _tracksList;
        private ScrollViewer _tracksScroll;

        private Border _logDrawer;
        private TextBox _logBox;
        private Button _btnToggleLog;

        private Ellipse _statusDot;
        private TextBlock _statusText;
        private ProgressBar _overallProgressBar;
        private TextBlock _overallPercentText;

        private readonly StringBuilder _logBuffer = new StringBuilder();

        public MainWindow()
        {
            _service.CleanupLeftoverUpdateArtifacts();
            _config = _service.LoadConfig();
            _outputDirectory = _config.OutputDir;

            Title = "Mixtape";
            Width = 900;
            Height = 670;
            MinWidth = 760;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BrushFromHex("#0D0E12");
            Foreground = BrushFromHex("#F4F4F5");
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            WindowChrome chrome = new WindowChrome
            {
                CaptionHeight = 44,
                CornerRadius = new CornerRadius(12),
                GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = new Thickness(6),
                UseAeroCaptionButtons = false
            };
            WindowChrome.SetWindowChrome(this, chrome);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;

            Resources.MergedDictionaries.Add(BuildStylesDictionary());
            Content = BuildLayout();

            Loaded += OnWindowLoaded;
            StateChanged += OnWindowStateChanged;
            Closing += OnWindowClosing;
        }

        private ResourceDictionary BuildStylesDictionary()
        {
            string xaml =
                "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "  <Style TargetType='ScrollBar'>" +
                "    <Setter Property='Width' Value='7'/>" +
                "    <Setter Property='MinWidth' Value='7'/>" +
                "    <Setter Property='Background' Value='Transparent'/>" +
                "    <Setter Property='Template'>" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType='ScrollBar'>" +
                "          <Grid Background='Transparent' Margin='2,4,2,4'>" +
                "            <Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "              <Track.Thumb>" +
                "                <Thumb>" +
                "                  <Thumb.Template>" +
                "                    <ControlTemplate TargetType='Thumb'>" +
                "                      <Border Background='#323748' CornerRadius='3.5'/>" +
                "                    </ControlTemplate>" +
                "                  </Thumb.Template>" +
                "                </Thumb>" +
                "              </Track.Thumb>" +
                "            </Track>" +
                "          </Grid>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +
                "  <Style x:Key='ModernProgressBar' TargetType='ProgressBar'>" +
                "    <Setter Property='Height' Value='5'/>" +
                "    <Setter Property='Background' Value='#232736'/>" +
                "    <Setter Property='Foreground' Value='#F43F5E'/>" +
                "    <Setter Property='Template'>" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType='ProgressBar'>" +
                "          <Grid x:Name='TemplateRoot' SnapsToDevicePixels='True'>" +
                "            <Border Background='{TemplateBinding Background}' CornerRadius='2.5'/>" +
                "            <Border x:Name='PART_Track' CornerRadius='2.5' ClipToBounds='True'>" +
                "              <Border x:Name='PART_Indicator' HorizontalAlignment='Left' Background='{TemplateBinding Foreground}' CornerRadius='2.5'/>" +
                "            </Border>" +
                "          </Grid>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +
                "  <Style x:Key='FlatButton' TargetType='Button'>" +
                "    <Setter Property='Cursor' Value='Hand'/>" +
                "    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "    <Setter Property='Template'>" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType='Button'>" +
                "          <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='{TemplateBinding Padding}'>" +
                "            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "          </Border>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property='IsMouseOver' Value='True'>" +
                "              <Setter TargetName='bd' Property='Opacity' Value='0.88'/>" +
                "            </Trigger>" +
                "            <Trigger Property='IsPressed' Value='True'>" +
                "              <Setter TargetName='bd' Property='Opacity' Value='0.72'/>" +
                "            </Trigger>" +
                "            <Trigger Property='IsEnabled' Value='False'>" +
                "              <Setter TargetName='bd' Property='Opacity' Value='0.45'/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +
                "  <Style x:Key='ChromeButton' TargetType='Button'>" +
                "    <Setter Property='Width' Value='36'/>" +
                "    <Setter Property='Height' Value='30'/>" +
                "    <Setter Property='Background' Value='Transparent'/>" +
                "    <Setter Property='Foreground' Value='#94A3B8'/>" +
                "    <Setter Property='BorderThickness' Value='0'/>" +
                "    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "    <Setter Property='Template'>" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType='Button'>" +
                "          <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='6'>" +
                "            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "          </Border>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property='IsMouseOver' Value='True'>" +
                "              <Setter TargetName='bd' Property='Background' Value='#232735'/>" +
                "              <Setter Property='Foreground' Value='#F8FAFC'/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +
                "  <Style x:Key='CloseChromeButton' TargetType='Button' BasedOn='{StaticResource ChromeButton}'>" +
                "    <Setter Property='Template'>" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType='Button'>" +
                "          <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='6'>" +
                "            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "          </Border>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property='IsMouseOver' Value='True'>" +
                "              <Setter TargetName='bd' Property='Background' Value='#E11D48'/>" +
                "              <Setter Property='Foreground' Value='#FFFFFF'/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +
                "</ResourceDictionary>";

            return (ResourceDictionary)XamlReader.Parse(xaml);
        }

        private UIElement BuildLayout()
        {
            _rootBorder = new Border
            {
                Background = BrushFromHex("#0D0E12"),
                BorderBrush = BrushFromHex("#242836"),
                BorderThickness = new Thickness(1)
            };

            Grid mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) }); // Titlebar
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });    // Update banner
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });    // URL + Dest
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });    // Log drawer
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) }); // Footer

            UIElement titleBar = BuildTitleBar();
            Grid.SetRow(titleBar, 0);
            mainGrid.Children.Add(titleBar);

            _updateBanner = BuildUpdateBanner();
            Grid.SetRow(_updateBanner, 1);
            mainGrid.Children.Add(_updateBanner);

            UIElement urlSection = BuildUrlSection();
            Grid.SetRow(urlSection, 2);
            mainGrid.Children.Add(urlSection);

            Grid contentHost = BuildContentHost();
            Grid.SetRow(contentHost, 3);
            mainGrid.Children.Add(contentHost);

            _logDrawer = BuildLogDrawer();
            Grid.SetRow(_logDrawer, 4);
            mainGrid.Children.Add(_logDrawer);

            UIElement footer = BuildFooter();
            Grid.SetRow(footer, 5);
            mainGrid.Children.Add(footer);

            _rootBorder.Child = mainGrid;
            return _rootBorder;
        }

        private UIElement BuildTitleBar()
        {
            Grid bar = new Grid
            {
                Background = BrushFromHex("#0D0E12"),
                Margin = new Thickness(16, 0, 10, 0)
            };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Left: Logo + Title + Version pill
            StackPanel left = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            Grid discIcon = CreateCassetteLogo(24);
            discIcon.Margin = new Thickness(0, 0, 10, 0);
            left.Children.Add(discIcon);

            TextBlock appName = new TextBlock
            {
                Text = "Mixtape",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#F4F4F5"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            left.Children.Add(appName);

            _versionPillButton = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#171A24"),
                BorderBrush = BrushFromHex("#282D3D"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 9, 4),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Comprobar actualizaciones de yt-dlp.exe en GitHub"
            };
            WindowChrome.SetIsHitTestVisibleInChrome(_versionPillButton, true);
            _versionPillButton.Click += OnCheckUpdateClicked;

            StackPanel pillContent = new StackPanel { Orientation = Orientation.Horizontal };
            System.Windows.Shapes.Path ghIcon = CreatePathIcon(
                "M12 2C6.48 2 2 6.48 2 12c0 4.42 2.87 8.17 6.84 9.5.5.09.68-.22.68-.48 0-.24-.01-.87-.01-1.71-2.78.6-3.37-1.34-3.37-1.34-.45-1.15-1.11-1.46-1.11-1.46-.91-.62.07-.61.07-.61 1 .07 1.53 1.03 1.53 1.03.89 1.53 2.34 1.09 2.91.83.09-.65.35-1.09.63-1.34-2.22-.25-4.56-1.11-4.56-4.95 0-1.09.39-1.99 1.03-2.69-.1-.25-.45-1.27.1-2.65 0 0 .84-.27 2.75 1.03A9.56 9.56 0 0112 6.84c.85 0 1.71.11 2.51.34 1.91-1.3 2.75-1.03 2.75-1.03.55 1.38.2 2.4.1 2.65.64.7 1.03 1.6 1.03 2.69 0 3.85-2.34 4.7-4.57 4.95.36.31.68.92.68 1.85 0 1.34-.01 2.42-.01 2.75 0 .27.18.58.69.48A10.01 10.01 0 0022 12c0-5.52-4.48-10-10-10z",
                12,
                BrushFromHex("#94A3B8"));
            ghIcon.Margin = new Thickness(0, 0, 6, 0);
            _versionPillText = new TextBlock
            {
                Text = "yt-dlp ...",
                FontSize = 11.5,
                Foreground = BrushFromHex("#CBD5E1"),
                VerticalAlignment = VerticalAlignment.Center
            };
            pillContent.Children.Add(ghIcon);
            pillContent.Children.Add(_versionPillText);
            _versionPillButton.Content = pillContent;
            left.Children.Add(_versionPillButton);

            Button btnExplore = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromArgb(26, 244, 63, 94),
                BorderBrush = BrushFromArgb(75, 244, 63, 94),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Abrir https://music.youtube.com/explore en el navegador"
            };
            WindowChrome.SetIsHitTestVisibleInChrome(btnExplore, true);
            btnExplore.Click += delegate { OpenUrlInBrowser("https://music.youtube.com/explore"); };

            StackPanel exploreContent = new StackPanel { Orientation = Orientation.Horizontal };
            System.Windows.Shapes.Path exploreIcon = CreatePathIcon(
                "M12 2a10 10 0 100 20 10 10 0 000-20zm3.9 6.1l-2.3 5.5-5.5 2.3 2.3-5.5 5.5-2.3z",
                12,
                BrushFromHex("#FDA4AF"));
            exploreIcon.Margin = new Thickness(0, 0, 6, 0);
            exploreContent.Children.Add(exploreIcon);
            exploreContent.Children.Add(new TextBlock
            {
                Text = "Explorar YT Music ↗",
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#FDA4AF"),
                VerticalAlignment = VerticalAlignment.Center
            });
            btnExplore.Content = exploreContent;
            left.Children.Add(btnExplore);

            Grid.SetColumn(left, 0);
            bar.Children.Add(left);

            // Right: FFmpeg badge + Window controls
            StackPanel right = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            Border ffmpegPill = new Border
            {
                Background = BrushFromHex("#151821"),
                BorderBrush = BrushFromHex("#232736"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel ffStack = new StackPanel { Orientation = Orientation.Horizontal };
            _ffmpegDot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = BrushFromHex("#10B981"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            _ffmpegText = new TextBlock
            {
                Text = "FFmpeg",
                FontSize = 11,
                Foreground = BrushFromHex("#94A3B8"),
                VerticalAlignment = VerticalAlignment.Center
            };
            ffStack.Children.Add(_ffmpegDot);
            ffStack.Children.Add(_ffmpegText);
            ffmpegPill.Child = ffStack;
            right.Children.Add(ffmpegPill);

            Button btnMin = new Button
            {
                Style = (Style)Resources["ChromeButton"],
                Content = new TextBlock { Text = "─", FontSize = 11, Margin = new Thickness(0, 0, 0, 2) },
                ToolTip = "Minimizar"
            };
            WindowChrome.SetIsHitTestVisibleInChrome(btnMin, true);
            btnMin.Click += delegate { WindowState = WindowState.Minimized; };

            _maximizeGlyph = new TextBlock { Text = "□", FontSize = 12 };
            _btnMaximize = new Button
            {
                Style = (Style)Resources["ChromeButton"],
                Content = _maximizeGlyph,
                ToolTip = "Maximizar"
            };
            WindowChrome.SetIsHitTestVisibleInChrome(_btnMaximize, true);
            _btnMaximize.Click += delegate
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            };

            Button btnClose = new Button
            {
                Style = (Style)Resources["CloseChromeButton"],
                Content = new TextBlock { Text = "✕", FontSize = 11.5 },
                ToolTip = "Cerrar"
            };
            WindowChrome.SetIsHitTestVisibleInChrome(btnClose, true);
            btnClose.Click += delegate { Close(); };

            right.Children.Add(btnMin);
            right.Children.Add(_btnMaximize);
            right.Children.Add(btnClose);

            Grid.SetColumn(right, 2);
            bar.Children.Add(right);

            return bar;
        }

        private Border BuildUpdateBanner()
        {
            Border banner = new Border
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(18, 4, 18, 6),
                Padding = new Thickness(14, 10, 14, 10),
                Background = BrushFromHex("#1A1726"),
                BorderBrush = BrushFromHex("#4C2B48"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10)
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _updateBannerTitle = new TextBlock
            {
                Text = "Nueva versión de yt-dlp disponible",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#FCE7F3")
            };
            _updateBannerSubtitle = new TextBlock
            {
                Text = "",
                FontSize = 11.5,
                Foreground = BrushFromHex("#CBD5E1"),
                Margin = new Thickness(0, 2, 0, 0)
            };
            _updateProgressBar = new ProgressBar
            {
                Style = (Style)Resources["ModernProgressBar"],
                Margin = new Thickness(0, 7, 16, 0),
                Visibility = Visibility.Collapsed
            };
            textCol.Children.Add(_updateBannerTitle);
            textCol.Children.Add(_updateBannerSubtitle);
            textCol.Children.Add(_updateProgressBar);
            Grid.SetColumn(textCol, 0);
            g.Children.Add(textCol);

            StackPanel btnCol = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _btnApplyUpdate = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#F43F5E"),
                Foreground = Brushes.White,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Content = new TextBlock { Text = "Actualizar ahora", FontSize = 12, FontWeight = FontWeights.SemiBold }
            };
            _btnApplyUpdate.Click += OnApplyUpdateClicked;

            _btnDismissUpdate = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#242736"),
                Foreground = BrushFromHex("#CBD5E1"),
                Padding = new Thickness(10, 6, 10, 6),
                Content = new TextBlock { Text = "Más tarde", FontSize = 12 }
            };
            _btnDismissUpdate.Click += delegate { _updateBanner.Visibility = Visibility.Collapsed; };

            btnCol.Children.Add(_btnApplyUpdate);
            btnCol.Children.Add(_btnDismissUpdate);
            Grid.SetColumn(btnCol, 1);
            g.Children.Add(btnCol);

            banner.Child = g;
            return banner;
        }

        private UIElement BuildUrlSection()
        {
            StackPanel stack = new StackPanel
            {
                Margin = new Thickness(18, 6, 18, 12)
            };

            // Search / URL input card
            Border inputCard = new Border
            {
                Background = BrushFromHex("#15171E"),
                BorderBrush = BrushFromHex("#262A38"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 7, 7, 7)
            };

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            System.Windows.Shapes.Path linkIcon = CreatePathIcon(
                "M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71 M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71",
                15,
                BrushFromHex("#64748B"));
            linkIcon.Stroke = BrushFromHex("#64748B");
            linkIcon.StrokeThickness = 1.8;
            linkIcon.Fill = Brushes.Transparent;
            linkIcon.Margin = new Thickness(2, 0, 10, 0);
            Grid.SetColumn(linkIcon, 0);
            row.Children.Add(linkIcon);

            Grid textHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            _urlPlaceholder = new TextBlock
            {
                Text = "Pega aquí la URL del álbum o playlist de YouTube Music...",
                FontSize = 13.5,
                Foreground = BrushFromHex("#5A6478"),
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center
            };
            _urlBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = BrushFromHex("#F4F4F5"),
                CaretBrush = BrushFromHex("#F43F5E"),
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0, 3, 6, 3)
            };
            _urlBox.TextChanged += delegate
            {
                bool empty = string.IsNullOrEmpty(_urlBox.Text);
                _urlPlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                _btnClearUrl.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            };
            _urlBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    StartDetect();
                }
            };
            _urlBox.GotFocus += delegate { inputCard.BorderBrush = BrushFromHex("#F43F5E"); };
            _urlBox.LostFocus += delegate { inputCard.BorderBrush = BrushFromHex("#262A38"); };

            textHost.Children.Add(_urlPlaceholder);
            textHost.Children.Add(_urlBox);
            Grid.SetColumn(textHost, 1);
            row.Children.Add(textHost);

            _btnClearUrl = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = Brushes.Transparent,
                Foreground = BrushFromHex("#64748B"),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(2, 0, 2, 0),
                Visibility = Visibility.Collapsed,
                ToolTip = "Limpiar URL",
                Content = new TextBlock { Text = "✕", FontSize = 11.5 }
            };
            _btnClearUrl.Click += delegate
            {
                _urlBox.Text = "";
                _urlBox.Focus();
            };
            Grid.SetColumn(_btnClearUrl, 2);
            row.Children.Add(_btnClearUrl);

            _btnPaste = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#1F2330"),
                Foreground = BrushFromHex("#CBD5E1"),
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(4, 0, 6, 0),
                ToolTip = "Pegar enlace del portapapeles y detectar",
                Content = new TextBlock { Text = "Pegar", FontSize = 12.5, FontWeight = FontWeights.Medium }
            };
            _btnPaste.Click += OnPasteClicked;
            Grid.SetColumn(_btnPaste, 3);
            row.Children.Add(_btnPaste);

            _btnDetect = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#F43F5E"),
                Foreground = Brushes.White,
                Padding = new Thickness(16, 7, 16, 7),
                Content = (_btnDetectText = new TextBlock { Text = "Detectar disco", FontSize = 12.5, FontWeight = FontWeights.SemiBold })
            };
            _btnDetect.Click += delegate { StartDetect(); };
            Grid.SetColumn(_btnDetect, 4);
            row.Children.Add(_btnDetect);

            inputCard.Child = row;
            stack.Children.Add(inputCard);

            // Output destination sub-bar
            Grid destBar = new Grid { Margin = new Thickness(4, 8, 4, 0) };
            destBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            destBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            destBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel destLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Shapes.Path folderIcon = CreatePathIcon(
                "M3 7v10a2 2 0 002 2h14a2 2 0 002-2V9a2 2 0 00-2-2h-6l-2-2H5a2 2 0 00-2 2z",
                13,
                BrushFromHex("#64748B"));
            folderIcon.Margin = new Thickness(0, 0, 7, 0);
            destLeft.Children.Add(folderIcon);
            destLeft.Children.Add(new TextBlock
            {
                Text = "Destino:",
                FontSize = 11.5,
                Foreground = BrushFromHex("#64748B"),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(destLeft, 0);
            destBar.Children.Add(destLeft);

            _outputDirText = new TextBlock
            {
                Text = FormatDisplayPath(_outputDirectory),
                ToolTip = _outputDirectory,
                FontSize = 11.5,
                Foreground = BrushFromHex("#94A3B8"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(_outputDirText, 1);
            destBar.Children.Add(_outputDirText);

            StackPanel destActions = new StackPanel { Orientation = Orientation.Horizontal };
            Button btnChangeDir = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#171A23"),
                BorderBrush = BrushFromHex("#252A38"),
                BorderThickness = new Thickness(1),
                Foreground = BrushFromHex("#CBD5E1"),
                Padding = new Thickness(9, 3.5, 9, 3.5),
                Margin = new Thickness(0, 0, 6, 0),
                Content = new TextBlock { Text = "Cambiar", FontSize = 11 }
            };
            btnChangeDir.Click += OnChangeOutputDirClicked;

            Button btnOpenDir = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#171A23"),
                BorderBrush = BrushFromHex("#252A38"),
                BorderThickness = new Thickness(1),
                Foreground = BrushFromHex("#CBD5E1"),
                Padding = new Thickness(9, 3.5, 9, 3.5),
                Content = new TextBlock { Text = "Abrir carpeta", FontSize = 11 }
            };
            btnOpenDir.Click += delegate { OpenFolderInExplorer(_outputDirectory); };

            destActions.Children.Add(btnChangeDir);
            destActions.Children.Add(btnOpenDir);
            Grid.SetColumn(destActions, 2);
            destBar.Children.Add(destActions);

            stack.Children.Add(destBar);

            // Post-processing & Network Auto-Move bar
            Grid postBar = new Grid { Margin = new Thickness(4, 6, 4, 0) };
            postBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            postBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            postBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            postBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _chkNormalizeTags = new CheckBox
            {
                IsChecked = _config.NormalizeTagsEnabled,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = BrushFromHex("#CBD5E1"),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 14, 0),
                Content = "Normalizar etiquetas (BBDD)",
                ToolTip = "Consulta MusicBrainz e iTunes para corregir álbum, artista, año, pista, género, carátula y eliminar comentarios."
            };
            _chkNormalizeTags.Checked += delegate { SaveCurrentConfig(); };
            _chkNormalizeTags.Unchecked += delegate { SaveCurrentConfig(); };
            Grid.SetColumn(_chkNormalizeTags, 0);
            postBar.Children.Add(_chkNormalizeTags);

            _chkAutoMove = new CheckBox
            {
                IsChecked = _config.AutoMoveEnabled,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = BrushFromHex("#CBD5E1"),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 8, 0),
                Content = "Mover a red:",
                ToolTip = "Mueve automáticamente la carpeta del disco etiquetado a la ruta local o de red indicada."
            };
            _chkAutoMove.Checked += delegate { UpdateAutoMoveUiState(); SaveCurrentConfig(); };
            _chkAutoMove.Unchecked += delegate { UpdateAutoMoveUiState(); SaveCurrentConfig(); };
            Grid.SetColumn(_chkAutoMove, 1);
            postBar.Children.Add(_chkAutoMove);

            Border autoMoveInputBorder = new Border
            {
                Background = BrushFromHex("#141720"),
                BorderBrush = BrushFromHex("#252A38"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid autoMoveInputGrid = new Grid();
            _autoMovePlaceholder = new TextBlock
            {
                Text = @"Ej: \\SERVIDOR\Musica o Z:\Musica",
                FontSize = 11,
                Foreground = BrushFromHex("#475569"),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Visibility = string.IsNullOrEmpty(_config.AutoMoveDir) ? Visibility.Visible : Visibility.Collapsed
            };
            _autoMoveDirBox = new TextBox
            {
                Text = _config.AutoMoveDir ?? string.Empty,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = BrushFromHex("#CBD5E1"),
                CaretBrush = BrushFromHex("#F43F5E"),
                FontSize = 11,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _autoMoveDirBox.TextChanged += delegate
            {
                _autoMovePlaceholder.Visibility = string.IsNullOrEmpty(_autoMoveDirBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            };
            _autoMoveDirBox.LostFocus += delegate { SaveCurrentConfig(); };
            _autoMoveDirBox.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.Key == Key.Enter)
                {
                    SaveCurrentConfig();
                    Keyboard.ClearFocus();
                }
            };
            autoMoveInputGrid.Children.Add(_autoMovePlaceholder);
            autoMoveInputGrid.Children.Add(_autoMoveDirBox);
            autoMoveInputBorder.Child = autoMoveInputGrid;
            Grid.SetColumn(autoMoveInputBorder, 2);
            postBar.Children.Add(autoMoveInputBorder);

            _btnBrowseAutoMove = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#171A23"),
                BorderBrush = BrushFromHex("#252A38"),
                BorderThickness = new Thickness(1),
                Foreground = BrushFromHex("#CBD5E1"),
                Padding = new Thickness(9, 3.5, 9, 3.5),
                Content = new TextBlock { Text = "Seleccionar", FontSize = 11 }
            };
            _btnBrowseAutoMove.Click += OnBrowseAutoMoveDirClicked;
            Grid.SetColumn(_btnBrowseAutoMove, 3);
            postBar.Children.Add(_btnBrowseAutoMove);

            UpdateAutoMoveUiState();
            stack.Children.Add(postBar);
            return stack;
        }

        private Grid BuildContentHost()
        {
            Grid host = new Grid { Margin = new Thickness(18, 0, 18, 12) };

            _emptyStateView = BuildEmptyState();
            _loadingStateView = BuildLoadingState();
            _albumContentView = BuildAlbumView();

            _loadingStateView.Visibility = Visibility.Collapsed;
            _albumContentView.Visibility = Visibility.Collapsed;

            host.Children.Add(_emptyStateView);
            host.Children.Add(_loadingStateView);
            host.Children.Add(_albumContentView);

            return host;
        }

        private Grid BuildEmptyState()
        {
            Grid g = new Grid();
            Border card = new Border
            {
                Background = BrushFromHex("#12141B"),
                BorderBrush = BrushFromHex("#202432"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14)
            };

            StackPanel center = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(32)
            };

            Grid logo = CreateCassetteLogo(78);
            logo.HorizontalAlignment = HorizontalAlignment.Center;
            logo.Margin = new Thickness(0, 0, 0, 18);
            center.Children.Add(logo);

            center.Children.Add(new TextBlock
            {
                Text = "Listo para descargar tu música",
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#F4F4F5"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            });

            center.Children.Add(new TextBlock
            {
                Text = "Introduce la URL de un álbum o playlist de YouTube Music.\nSe detectará la carátula cuadrada 1:1 y todas sus pistas en MP3.",
                FontSize = 12.5,
                Foreground = BrushFromHex("#7C869B"),
                TextAlignment = TextAlignment.Center,
                LineHeight = 19,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 18)
            });

            StackPanel emptyActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            Button quickPaste = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#1D212D"),
                BorderBrush = BrushFromHex("#2D3345"),
                BorderThickness = new Thickness(1),
                Foreground = BrushFromHex("#E2E8F0"),
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 8, 0),
                Content = new TextBlock { Text = "Pegar URL del portapapeles", FontSize = 12.5, FontWeight = FontWeights.Medium }
            };
            quickPaste.Click += OnPasteClicked;

            Button quickExplore = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromArgb(26, 244, 63, 94),
                BorderBrush = BrushFromArgb(80, 244, 63, 94),
                BorderThickness = new Thickness(1),
                Foreground = BrushFromHex("#FDA4AF"),
                Padding = new Thickness(14, 8, 14, 8),
                ToolTip = "https://music.youtube.com/explore",
                Content = new TextBlock { Text = "Abrir YouTube Music Explore ↗", FontSize = 12.5, FontWeight = FontWeights.Medium }
            };
            quickExplore.Click += delegate { OpenUrlInBrowser("https://music.youtube.com/explore"); };

            emptyActions.Children.Add(quickPaste);
            emptyActions.Children.Add(quickExplore);
            center.Children.Add(emptyActions);

            card.Child = center;
            g.Children.Add(card);
            return g;
        }

        private Grid BuildLoadingState()
        {
            Grid g = new Grid();
            Border card = new Border
            {
                Background = BrushFromHex("#12141B"),
                BorderBrush = BrushFromHex("#202432"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14)
            };

            StackPanel center = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 340
            };

            _loadingStateText = new TextBlock
            {
                Text = "Analizando enlace y obteniendo pistas...",
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#E2E8F0"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14)
            };
            center.Children.Add(_loadingStateText);

            ProgressBar pb = new ProgressBar
            {
                Style = (Style)Resources["ModernProgressBar"],
                IsIndeterminate = true,
                Height = 5,
                Margin = new Thickness(0, 0, 0, 16)
            };
            center.Children.Add(pb);

            Button btnCancelDetect = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#1F2330"),
                Foreground = BrushFromHex("#CBD5E1"),
                Padding = new Thickness(14, 6, 14, 6),
                HorizontalAlignment = HorizontalAlignment.Center,
                Content = new TextBlock { Text = "Cancelar", FontSize = 12 }
            };
            btnCancelDetect.Click += delegate
            {
                if (_detectCts != null) _detectCts.Cancel();
            };
            center.Children.Add(btnCancelDetect);

            card.Child = center;
            g.Children.Add(card);
            return g;
        }

        private Grid BuildAlbumView()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Album Hero Card
            Border heroCard = new Border
            {
                Background = BrushFromHex("#15171E"),
                BorderBrush = BrushFromHex("#252938"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, 0, 12)
            };

            Grid heroGrid = new Grid();
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Cover Art Box (128x128 square crop)
            _coverBrush = new ImageBrush { Stretch = Stretch.UniformToFill };
            Border coverFrame = new Border
            {
                Width = 128,
                Height = 128,
                CornerRadius = new CornerRadius(10),
                Background = BrushFromHex("#1D212D"),
                BorderBrush = BrushFromHex("#2E3446"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 18, 0),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Opacity = 0.45
                }
            };

            Grid coverInner = new Grid();
            Border coverImgBorder = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = _coverBrush
            };
            coverInner.Children.Add(coverImgBorder);

            _coverResBadge = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(185, 13, 14, 18)),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 2, 5, 2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 6, 6),
                Visibility = Visibility.Collapsed
            };
            _coverResText = new TextBlock { FontSize = 10, Foreground = BrushFromHex("#E2E8F0") };
            _coverResBadge.Child = _coverResText;
            coverInner.Children.Add(_coverResBadge);

            coverFrame.Child = coverInner;
            Grid.SetColumn(coverFrame, 0);
            heroGrid.Children.Add(coverFrame);

            // Metadata Center Column
            StackPanel metaCol = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };

            StackPanel pillsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 8)
            };

            Border kindBadge = new Border
            {
                Background = BrushFromArgb(38, 244, 63, 94),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2.5, 7, 2.5),
                Margin = new Thickness(0, 0, 6, 0)
            };
            _albumKindText = new TextBlock
            {
                Text = "ÁLBUM",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#FDA4AF")
            };
            kindBadge.Child = _albumKindText;
            pillsRow.Children.Add(kindBadge);

            _albumYearBadge = new Border
            {
                Background = BrushFromHex("#222634"),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2.5, 7, 2.5),
                Margin = new Thickness(0, 0, 6, 0),
                Visibility = Visibility.Collapsed
            };
            _albumYearText = new TextBlock
            {
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#CBD5E1")
            };
            _albumYearBadge.Child = _albumYearText;
            pillsRow.Children.Add(_albumYearBadge);

            Border fmtBadge = new Border
            {
                Background = BrushFromHex("#1C202C"),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2.5, 7, 2.5)
            };
            fmtBadge.Child = new TextBlock
            {
                Text = "MP3 V0 · Cover 1:1",
                FontSize = 10.5,
                Foreground = BrushFromHex("#94A3B8")
            };
            pillsRow.Children.Add(fmtBadge);
            metaCol.Children.Add(pillsRow);

            _albumTitleText = new TextBlock
            {
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#FAFAFA"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 4)
            };
            metaCol.Children.Add(_albumTitleText);

            _albumArtistText = new TextBlock
            {
                FontSize = 14,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex("#CBD5E1"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 8)
            };
            metaCol.Children.Add(_albumArtistText);

            _albumSummaryText = new TextBlock
            {
                FontSize = 12,
                Foreground = BrushFromHex("#7C869B")
            };
            metaCol.Children.Add(_albumSummaryText);

            Grid.SetColumn(metaCol, 1);
            heroGrid.Children.Add(metaCol);

            // Right Action Column
            StackPanel actionCol = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            _btnDownload = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#F43F5E"),
                Foreground = Brushes.White,
                Padding = new Thickness(18, 10, 18, 10),
                MinWidth = 148
            };
            _btnDownload.Click += OnDownloadOrCancelClicked;

            StackPanel dlContent = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _btnDownloadIcon = CreatePathIcon(
                "M12 3v12m0 0l-4-4m4 4l4-4M4 17v2a2 2 0 002 2h12a2 2 0 002-2v-2",
                15,
                Brushes.White);
            _btnDownloadIcon.Stroke = Brushes.White;
            _btnDownloadIcon.StrokeThickness = 2;
            _btnDownloadIcon.Fill = Brushes.Transparent;
            _btnDownloadIcon.Margin = new Thickness(0, 0, 8, 0);
            _btnDownloadText = new TextBlock
            {
                Text = "Descargar CD",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            dlContent.Children.Add(_btnDownloadIcon);
            dlContent.Children.Add(_btnDownloadText);
            _btnDownload.Content = dlContent;
            actionCol.Children.Add(_btnDownload);

            _btnOpenAlbumFolder = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromArgb(36, 16, 185, 129),
                BorderBrush = BrushFromArgb(90, 16, 185, 129),
                BorderThickness = new Thickness(1),
                Foreground = BrushFromHex("#6EE7B7"),
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed,
                Content = new TextBlock { Text = "Abrir carpeta del CD", FontSize = 12, FontWeight = FontWeights.Medium }
            };
            _btnOpenAlbumFolder.Click += delegate
            {
                string folder = !string.IsNullOrWhiteSpace(_lastAlbumFolder) && Directory.Exists(_lastAlbumFolder)
                    ? _lastAlbumFolder
                    : _outputDirectory;
                OpenFolderInExplorer(folder);
            };
            actionCol.Children.Add(_btnOpenAlbumFolder);

            Grid.SetColumn(actionCol, 2);
            heroGrid.Children.Add(actionCol);

            heroCard.Child = heroGrid;
            Grid.SetRow(heroCard, 0);
            g.Children.Add(heroCard);

            // Tracklist Card
            Border listCard = new Border
            {
                Background = BrushFromHex("#15171E"),
                BorderBrush = BrushFromHex("#252938"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14)
            };

            Grid listGrid = new Grid();
            listGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Column headers
            Border headerBorder = new Border
            {
                BorderBrush = BrushFromHex("#222634"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 10, 22, 10)
            };
            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(126) });

            hdr.Children.Add(CreateHeaderLabel("#", 0, TextAlignment.Left));
            hdr.Children.Add(CreateHeaderLabel("PISTA", 1, TextAlignment.Left));
            TextBlock durHdr = CreateHeaderLabel("DURACIÓN", 2, TextAlignment.Right);
            durHdr.Margin = new Thickness(0, 0, 14, 0);
            hdr.Children.Add(durHdr);
            hdr.Children.Add(CreateHeaderLabel("ESTADO", 3, TextAlignment.Right));
            headerBorder.Child = hdr;
            Grid.SetRow(headerBorder, 0);
            listGrid.Children.Add(headerBorder);

            _tracksList = new ItemsControl
            {
                ItemTemplate = BuildTrackItemTemplate()
            };
            _tracksScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(6, 4, 6, 6),
                Content = _tracksList
            };
            Grid.SetRow(_tracksScroll, 1);
            listGrid.Children.Add(_tracksScroll);

            listCard.Child = listGrid;
            Grid.SetRow(listCard, 1);
            g.Children.Add(listCard);

            return g;
        }

        private DataTemplate BuildTrackItemTemplate()
        {
            string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "              xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "  <Border x:Name='rowBd' CornerRadius='8' Padding='10,8,12,8' Margin='0,1,0,1' Background='Transparent'>" +
                "    <Grid>" +
                "      <Grid.ColumnDefinitions>" +
                "        <ColumnDefinition Width='40'/>" +
                "        <ColumnDefinition Width='*'/>" +
                "        <ColumnDefinition Width='74'/>" +
                "        <ColumnDefinition Width='126'/>" +
                "      </Grid.ColumnDefinitions>" +
                "      <TextBlock Grid.Column='0' Text='{Binding NumberText}' FontSize='12' FontFamily='Consolas, Segoe UI' Foreground='#64748B' VerticalAlignment='Center'/>" +
                "      <StackPanel Grid.Column='1' VerticalAlignment='Center' Margin='0,0,12,0'>" +
                "        <TextBlock Text='{Binding Title}' FontSize='13' FontWeight='Medium' Foreground='#F1F5F9' TextTrimming='CharacterEllipsis'/>" +
                "        <TextBlock Text='{Binding Artist}' FontSize='11' Foreground='#64748B' TextTrimming='CharacterEllipsis'/>" +
                "      </StackPanel>" +
                "      <TextBlock Grid.Column='2' Text='{Binding DurationText}' FontSize='12' FontFamily='Consolas, Segoe UI' Foreground='#94A3B8' TextAlignment='Right' VerticalAlignment='Center' Margin='0,0,14,0'/>" +
                "      <StackPanel Grid.Column='3' HorizontalAlignment='Right' VerticalAlignment='Center'>" +
                "        <Border Background='{Binding StatusBackground}' CornerRadius='6' Padding='8,3,8,3' HorizontalAlignment='Right'>" +
                "          <TextBlock Text='{Binding StatusText}' FontSize='11' FontWeight='SemiBold' Foreground='{Binding StatusForeground}'/>" +
                "        </Border>" +
                "        <ProgressBar Value='{Binding Progress}' Maximum='100' Height='3' Width='96' Margin='0,4,0,0' Background='#232736' Foreground='#F43F5E' BorderThickness='0'>" +
                "          <ProgressBar.Style>" +
                "            <Style TargetType='ProgressBar'>" +
                "              <Setter Property='Visibility' Value='Collapsed'/>" +
                "              <Style.Triggers>" +
                "                <DataTrigger Binding='{Binding ShowProgress}' Value='True'>" +
                "                  <Setter Property='Visibility' Value='Visible'/>" +
                "                </DataTrigger>" +
                "              </Style.Triggers>" +
                "            </Style>" +
                "          </ProgressBar.Style>" +
                "        </ProgressBar>" +
                "      </StackPanel>" +
                "    </Grid>" +
                "  </Border>" +
                "  <DataTemplate.Triggers>" +
                "    <Trigger Property='IsMouseOver' Value='True'>" +
                "      <Setter TargetName='rowBd' Property='Background' Value='#1B1F2A'/>" +
                "    </Trigger>" +
                "  </DataTemplate.Triggers>" +
                "</DataTemplate>";

            return (DataTemplate)XamlReader.Parse(xaml);
        }

        private Border BuildLogDrawer()
        {
            Border drawer = new Border
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(18, 0, 18, 8),
                Background = BrushFromHex("#090A0E"),
                BorderBrush = BrushFromHex("#222634"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Height = 135,
                Padding = new Thickness(10, 8, 10, 8)
            };

            _logBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = BrushFromHex("#94A3B8"),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.2,
                IsReadOnly = true,
                TextWrapping = TextWrapping.NoWrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
            };

            drawer.Child = _logBox;
            return drawer;
        }

        private UIElement BuildFooter()
        {
            Border footer = new Border
            {
                Background = BrushFromHex("#111319"),
                BorderBrush = BrushFromHex("#222634"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(18, 0, 18, 0)
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = BrushFromHex("#10B981"),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusText = new TextBlock
            {
                Text = "Listo",
                FontSize = 11.5,
                Foreground = BrushFromHex("#94A3B8"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            left.Children.Add(_statusDot);
            left.Children.Add(_statusText);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            _overallProgressBar = new ProgressBar
            {
                Style = (Style)Resources["ModernProgressBar"],
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 10, 0)
            };
            Grid.SetColumn(_overallProgressBar, 1);
            g.Children.Add(_overallProgressBar);

            _overallPercentText = new TextBlock
            {
                Text = "",
                FontSize = 11.5,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                Foreground = BrushFromHex("#CBD5E1"),
                VerticalAlignment = VerticalAlignment.Center,
                Width = 42,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid.SetColumn(_overallPercentText, 2);
            g.Children.Add(_overallPercentText);

            _btnToggleLog = new Button
            {
                Style = (Style)Resources["FlatButton"],
                Background = BrushFromHex("#1A1D27"),
                BorderBrush = BrushFromHex("#272B3A"),
                BorderThickness = new Thickness(1),
                Foreground = BrushFromHex("#94A3B8"),
                Padding = new Thickness(9, 4, 9, 4),
                VerticalAlignment = VerticalAlignment.Center,
                Content = new TextBlock { Text = ">_ Registro", FontSize = 11 }
            };
            _btnToggleLog.Click += delegate
            {
                bool open = _logDrawer.Visibility == Visibility.Visible;
                _logDrawer.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
                _btnToggleLog.Foreground = BrushFromHex(open ? "#94A3B8" : "#F43F5E");
            };
            Grid.SetColumn(_btnToggleLog, 3);
            g.Children.Add(_btnToggleLog);

            footer.Child = g;
            return footer;
        }

        private async void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            // Check FFmpeg presence; auto-download portable build if missing
            string ffSrc;
            _service.ResolveFfmpegLocation(out ffSrc);
            _ffmpegText.Text = "FFmpeg: " + ffSrc;
            _ffmpegDot.Fill = BrushFromHex(ffSrc == "No encontrado" ? "#F59E0B" : "#10B981");

            if (!_service.HasYtDlp)
            {
                await BootstrapYtDlpAsync();
            }
            else
            {
                _installedVersion = await _service.GetInstalledVersionAsync();
                _versionPillText.Text = "yt-dlp " + (_installedVersion ?? "?");
                await CheckUpdatesSilentAsync(false);
            }

            if (ffSrc == "No encontrado")
            {
                await BootstrapFfmpegAsync();
            }

            string jsLabel;
            _service.ResolveJsRuntimeFlag(out jsLabel);
            if (jsLabel == "No encontrado")
            {
                await BootstrapDenoAsync();
            }
        }

        private async Task BootstrapYtDlpAsync()
        {
            if (_isUpdating) return;
            _isUpdating = true;
            _versionPillText.Text = "Descargando yt-dlp...";
            _updateBannerTitle.Text = "yt-dlp.exe no encontrado — descargando desde GitHub";
            _updateBannerSubtitle.Text = "Preparando descarga inicial...";
            _btnApplyUpdate.Visibility = Visibility.Collapsed;
            _btnDismissUpdate.Visibility = Visibility.Collapsed;
            _updateProgressBar.Visibility = Visibility.Visible;
            _updateProgressBar.IsIndeterminate = true;
            _updateBanner.Visibility = Visibility.Visible;
            _btnDetect.IsEnabled = false;
            _btnDownload.IsEnabled = false;

            _updateCts = new CancellationTokenSource();
            IProgress<UpdateProgressInfo> prog = new Progress<UpdateProgressInfo>(delegate(UpdateProgressInfo info)
            {
                _updateBannerSubtitle.Text = info.Stage;
                _updateProgressBar.IsIndeterminate = info.IsIndeterminate;
                if (!info.IsIndeterminate) _updateProgressBar.Value = info.Percent;
                SetStatus(info.Stage, "#F43F5E");
            });

            try
            {
                string ver = await _service.DownloadInitialYtDlpAsync(prog, _updateCts.Token);
                _installedVersion = ver;
                _versionPillText.Text = "yt-dlp " + ver;
                _updateBanner.Visibility = Visibility.Collapsed;
                SetStatus("yt-dlp " + ver + " instalado en la carpeta portable.", "#10B981");
            }
            catch (Exception ex)
            {
                _versionPillText.Text = "yt-dlp faltante";
                _updateBannerSubtitle.Text = "No se pudo descargar yt-dlp: " + ex.Message;
                _updateProgressBar.Visibility = Visibility.Collapsed;
                SetStatus("Falta yt-dlp.exe: " + ex.Message, "#EF4444");
            }
            finally
            {
                _isUpdating = false;
                _btnApplyUpdate.Visibility = Visibility.Visible;
                _btnDismissUpdate.Visibility = Visibility.Visible;
                _btnDetect.IsEnabled = true;
                _btnDownload.IsEnabled = true;
            }
        }

        private async Task BootstrapFfmpegAsync()
        {
            if (_isDownloadingFfmpeg) return;
            _isDownloadingFfmpeg = true;
            _ffmpegText.Text = "FFmpeg: Descargando...";
            _ffmpegDot.Fill = BrushFromHex("#38BDF8");

            _updateBannerTitle.Text = "FFmpeg no detectado — descargando versión portable";
            _updateBannerSubtitle.Text = "Necesario para convertir a MP3 y recortar carátulas (yt-dlp/FFmpeg-Builds)...";
            _btnApplyUpdate.Visibility = Visibility.Collapsed;
            _btnDismissUpdate.Visibility = Visibility.Visible;
            ((TextBlock)_btnDismissUpdate.Content).Text = "Cancelar";
            _updateProgressBar.Visibility = Visibility.Visible;
            _updateProgressBar.IsIndeterminate = true;
            _updateBanner.Visibility = Visibility.Visible;

            _ffmpegCts = new CancellationTokenSource();
            RoutedEventHandler cancelHandler = null;
            cancelHandler = delegate
            {
                if (_ffmpegCts != null) _ffmpegCts.Cancel();
            };
            _btnDismissUpdate.Click += cancelHandler;

            IProgress<UpdateProgressInfo> prog = new Progress<UpdateProgressInfo>(delegate(UpdateProgressInfo info)
            {
                _updateBannerSubtitle.Text = info.Stage;
                _updateProgressBar.IsIndeterminate = info.IsIndeterminate;
                if (!info.IsIndeterminate) _updateProgressBar.Value = info.Percent;
                SetStatus(info.Stage, "#38BDF8");
            });

            try
            {
                await _service.DownloadPortableFfmpegAsync(prog, _ffmpegCts.Token);
                string ffSrc;
                _service.ResolveFfmpegLocation(out ffSrc);
                _ffmpegText.Text = "FFmpeg: " + ffSrc;
                _ffmpegDot.Fill = BrushFromHex("#10B981");
                _updateBanner.Visibility = Visibility.Collapsed;
                SetStatus("FFmpeg portable descargado correctamente.", "#10B981");
                AppendLog("[ffmpeg] FFmpeg portable instalado en ./ffmpeg/");
            }
            catch (OperationCanceledException)
            {
                _ffmpegText.Text = "FFmpeg: No encontrado";
                _ffmpegDot.Fill = BrushFromHex("#F59E0B");
                _updateBanner.Visibility = Visibility.Collapsed;
                SetStatus("Descarga de FFmpeg cancelada.", "#F59E0B");
            }
            catch (Exception ex)
            {
                _ffmpegText.Text = "FFmpeg: No encontrado";
                _ffmpegDot.Fill = BrushFromHex("#F59E0B");
                _updateBannerSubtitle.Text = "No se pudo descargar FFmpeg: " + ex.Message;
                _updateProgressBar.Visibility = Visibility.Collapsed;
                SetStatus("Error al descargar FFmpeg: " + FirstLine(ex.Message), "#EF4444");
                AppendLog("[ffmpeg] ERROR: " + ex.Message);
            }
            finally
            {
                _btnDismissUpdate.Click -= cancelHandler;
                ((TextBlock)_btnDismissUpdate.Content).Text = "Más tarde";
                _btnApplyUpdate.Visibility = Visibility.Visible;
                _isDownloadingFfmpeg = false;
            }
        }

        private async Task BootstrapDenoAsync()
        {
            if (_isDownloadingDeno) return;
            _isDownloadingDeno = true;

            _updateBannerTitle.Text = "Runtime JS (Deno) no detectado — descargando versión portable";
            _updateBannerSubtitle.Text = "Necesario para evitar errores 403 de YouTube (denoland/deno)...";
            _btnApplyUpdate.Visibility = Visibility.Collapsed;
            _btnDismissUpdate.Visibility = Visibility.Visible;
            ((TextBlock)_btnDismissUpdate.Content).Text = "Cancelar";
            _updateProgressBar.Visibility = Visibility.Visible;
            _updateProgressBar.IsIndeterminate = true;
            _updateBanner.Visibility = Visibility.Visible;

            _denoCts = new CancellationTokenSource();
            RoutedEventHandler cancelHandler = null;
            cancelHandler = delegate
            {
                if (_denoCts != null) _denoCts.Cancel();
            };
            _btnDismissUpdate.Click += cancelHandler;

            IProgress<UpdateProgressInfo> prog = new Progress<UpdateProgressInfo>(delegate(UpdateProgressInfo info)
            {
                _updateBannerSubtitle.Text = info.Stage;
                _updateProgressBar.IsIndeterminate = info.IsIndeterminate;
                if (!info.IsIndeterminate) _updateProgressBar.Value = info.Percent;
                SetStatus(info.Stage, "#38BDF8");
            });

            try
            {
                await _service.DownloadPortableDenoAsync(prog, _denoCts.Token);
                _updateBanner.Visibility = Visibility.Collapsed;
                SetStatus("Deno portable instalado en la carpeta de la app.", "#10B981");
                AppendLog("[deno] deno.exe instalado en ./");
            }
            catch (OperationCanceledException)
            {
                _updateBanner.Visibility = Visibility.Collapsed;
                SetStatus("Descarga de Deno cancelada.", "#F59E0B");
            }
            catch (Exception ex)
            {
                _updateBannerSubtitle.Text = "No se pudo descargar Deno: " + ex.Message;
                _updateProgressBar.Visibility = Visibility.Collapsed;
                SetStatus("Error al descargar Deno: " + FirstLine(ex.Message), "#EF4444");
                AppendLog("[deno] ERROR: " + ex.Message);
            }
            finally
            {
                _btnDismissUpdate.Click -= cancelHandler;
                ((TextBlock)_btnDismissUpdate.Content).Text = "Más tarde";
                _btnApplyUpdate.Visibility = Visibility.Visible;
                _isDownloadingDeno = false;
            }
        }

        private async void OnCheckUpdateClicked(object sender, RoutedEventArgs e)
        {
            if (_isUpdating) return;
            await CheckUpdatesSilentAsync(true);
        }

        private async Task CheckUpdatesSilentAsync(bool userInitiated)
        {
            try
            {
                if (userInitiated)
                {
                    _versionPillText.Text = "Comprobando...";
                    SetStatus("Consultando última versión de yt-dlp en GitHub...", "#38BDF8");
                }

                UpdateCheckResult res = await _service.CheckForUpdateAsync(_installedVersion);
                _installedVersion = res.CurrentVersion;
                _pendingUpdate = res;

                if (res.UpdateAvailable)
                {
                    _versionPillButton.Background = BrushFromArgb(42, 244, 63, 94);
                    _versionPillButton.BorderBrush = BrushFromArgb(120, 244, 63, 94);
                    _versionPillText.Text = "↑ Nueva: " + res.LatestVersion;
                    _versionPillText.Foreground = BrushFromHex("#FDA4AF");

                    _updateBannerTitle.Text = string.Format("Nueva versión de yt-dlp disponible: {0}", res.LatestVersion);
                    _updateBannerSubtitle.Text = string.Format("Versión instalada: {0}  ·  Paquete: {1} ({2:0.0} MB)",
                        res.CurrentVersion,
                        res.AssetName,
                        res.AssetSize / (1024.0 * 1024.0));
                    _updateBanner.Visibility = Visibility.Visible;

                    if (userInitiated)
                    {
                        SetStatus("Actualización disponible: " + res.LatestVersion, "#F43F5E");
                    }
                }
                else
                {
                    _versionPillButton.Background = BrushFromHex("#171A24");
                    _versionPillButton.BorderBrush = BrushFromHex("#282D3D");
                    _versionPillText.Text = "yt-dlp " + res.CurrentVersion;
                    _versionPillText.Foreground = BrushFromHex("#CBD5E1");

                    if (userInitiated)
                    {
                        SetStatus(string.Format("yt-dlp ya está actualizado ({0}).", res.CurrentVersion), "#10B981");
                    }
                }
            }
            catch (Exception ex)
            {
                _versionPillText.Text = "yt-dlp " + (_installedVersion ?? "?");
                if (userInitiated)
                {
                    SetStatus("No se pudo comprobar actualizaciones: " + ex.Message, "#F59E0B");
                }
            }
        }

        private async void OnApplyUpdateClicked(object sender, RoutedEventArgs e)
        {
            if (_isUpdating || _isDownloading || _isDetecting)
            {
                if (_isDownloading || _isDetecting)
                {
                    SetStatus("Espera a que termine la operación actual antes de actualizar yt-dlp.", "#F59E0B");
                }
                return;
            }
            if (_pendingUpdate == null || !_pendingUpdate.UpdateAvailable) return;

            _isUpdating = true;
            _btnApplyUpdate.IsEnabled = false;
            _btnDismissUpdate.IsEnabled = false;
            _btnDetect.IsEnabled = false;
            _btnDownload.IsEnabled = false;
            _updateProgressBar.Visibility = Visibility.Visible;
            _updateProgressBar.IsIndeterminate = false;
            _updateProgressBar.Value = 0;

            _updateCts = new CancellationTokenSource();
            IProgress<UpdateProgressInfo> prog = new Progress<UpdateProgressInfo>(delegate(UpdateProgressInfo info)
            {
                _updateBannerSubtitle.Text = info.Stage;
                _updateProgressBar.IsIndeterminate = info.IsIndeterminate;
                if (!info.IsIndeterminate) _updateProgressBar.Value = info.Percent;
                SetStatus(info.Stage, "#F43F5E");
            });

            try
            {
                string newVer = await _service.DownloadAndApplyUpdateAsync(_pendingUpdate, prog, _updateCts.Token);
                _installedVersion = newVer;
                _pendingUpdate = null;

                _updateBanner.Visibility = Visibility.Collapsed;
                _versionPillButton.Background = BrushFromHex("#171A24");
                _versionPillButton.BorderBrush = BrushFromHex("#282D3D");
                _versionPillText.Text = "yt-dlp " + newVer;
                _versionPillText.Foreground = BrushFromHex("#6EE7B7");
                SetStatus("yt-dlp actualizado correctamente a la versión " + newVer, "#10B981");
                AppendLog("[updater] yt-dlp actualizado a " + newVer);
            }
            catch (Exception ex)
            {
                _updateBannerSubtitle.Text = "Error al actualizar: " + ex.Message;
                _updateProgressBar.Visibility = Visibility.Collapsed;
                _btnApplyUpdate.IsEnabled = true;
                _btnDismissUpdate.IsEnabled = true;
                SetStatus("Error al actualizar yt-dlp: " + ex.Message, "#EF4444");
                AppendLog("[updater] ERROR: " + ex.Message);
            }
            finally
            {
                _isUpdating = false;
                _btnDetect.IsEnabled = true;
                _btnDownload.IsEnabled = true;
            }
        }

        private void OnPasteClicked(object sender, RoutedEventArgs e)
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    string txt = Clipboard.GetText().Trim();
                    if (!string.IsNullOrEmpty(txt))
                    {
                        _urlBox.Text = txt;
                        if (txt.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            txt.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        {
                            StartDetect();
                        }
                    }
                }
            }
            catch { }
        }

        private async void StartDetect()
        {
            if (_isDetecting || _isDownloading || _isUpdating) return;

            string url = (_urlBox.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                SetStatus("Introduce primero una URL válida.", "#F59E0B");
                _urlBox.Focus();
                return;
            }
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("La URL debe empezar por http:// o https://", "#F59E0B");
                return;
            }

            _isDetecting = true;
            _btnDetect.IsEnabled = false;
            _btnDetectText.Text = "Detectando...";
            _btnPaste.IsEnabled = false;
            _emptyStateView.Visibility = Visibility.Collapsed;
            _albumContentView.Visibility = Visibility.Collapsed;
            _loadingStateView.Visibility = Visibility.Visible;
            _loadingStateText.Text = "Analizando enlace y obteniendo pistas...";
            _btnOpenAlbumFolder.Visibility = Visibility.Collapsed;
            _lastAlbumFolder = null;
            _overallProgressBar.Value = 0;
            _overallPercentText.Text = "";
            SetStatus("Detectando pistas y carátula...", "#38BDF8");

            _detectCts = new CancellationTokenSource();
            try
            {
                AlbumInfo info = await _service.InspectUrlAsync(url, _detectCts.Token);
                _currentAlbum = info;
                BindAlbumToUi(info);

                _loadingStateView.Visibility = Visibility.Collapsed;
                _albumContentView.Visibility = Visibility.Visible;
                SetStatus(string.Format("Disco detectado: {0} ({1})", info.Title, info.SummaryText), "#10B981");
            }
            catch (OperationCanceledException)
            {
                _loadingStateView.Visibility = Visibility.Collapsed;
                if (_currentAlbum != null) _albumContentView.Visibility = Visibility.Visible;
                else _emptyStateView.Visibility = Visibility.Visible;
                SetStatus("Detección cancelada.", "#94A3B8");
            }
            catch (Exception ex)
            {
                _loadingStateView.Visibility = Visibility.Collapsed;
                if (_currentAlbum != null) _albumContentView.Visibility = Visibility.Visible;
                else _emptyStateView.Visibility = Visibility.Visible;
                SetStatus("No se pudo detectar el disco: " + FirstLine(ex.Message), "#EF4444");
                AppendLog("[detect] ERROR: " + ex.Message);
            }
            finally
            {
                _isDetecting = false;
                _btnDetect.IsEnabled = true;
                _btnDetectText.Text = "Detectar disco";
                _btnPaste.IsEnabled = true;
            }
        }

        private void BindAlbumToUi(AlbumInfo info)
        {
            _albumKindText.Text = info.KindLabel ?? "ÁLBUM";
            if (info.HasYear)
            {
                _albumYearText.Text = info.Year;
                _albumYearBadge.Visibility = Visibility.Visible;
            }
            else
            {
                _albumYearBadge.Visibility = Visibility.Collapsed;
            }

            _albumTitleText.Text = info.Title;
            _albumTitleText.ToolTip = info.Title;
            _albumArtistText.Text = info.Artist;
            _albumSummaryText.Text = info.SummaryText;

            _coverBrush.ImageSource = info.CoverImage;
            if (!string.IsNullOrWhiteSpace(info.CoverResolution))
            {
                _coverResText.Text = info.CoverResolution;
                _coverResBadge.Visibility = Visibility.Visible;
            }
            else
            {
                _coverResBadge.Visibility = Visibility.Collapsed;
            }

            _tracksList.ItemsSource = info.Tracks;
            ResetDownloadButtonVisual();
        }

        private async void OnDownloadOrCancelClicked(object sender, RoutedEventArgs e)
        {
            if (_isDownloading)
            {
                if (_downloadCts != null) _downloadCts.Cancel();
                SetStatus("Cancelando descarga...", "#F59E0B");
                return;
            }

            if (_currentAlbum == null || _isDetecting || _isUpdating) return;

            SaveCurrentConfig();

            string ffSrc;
            _service.ResolveFfmpegLocation(out ffSrc);
            if (ffSrc == "No encontrado")
            {
                MessageBoxResult mr = MessageBox.Show(
                    "No se detectó ffmpeg.exe ni en la carpeta portable ni en el sistema.\n" +
                    "yt-dlp necesita FFmpeg para convertir a MP3 y recortar/incrustar la carátula.\n\n" +
                    "¿Quieres intentar descargar de todas formas?",
                    "FFmpeg no encontrado",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (mr != MessageBoxResult.Yes) return;
            }

            // Reset track states
            for (int i = 0; i < _currentAlbum.Tracks.Count; i++)
            {
                _currentAlbum.Tracks[i].State = TrackState.Pending;
                _currentAlbum.Tracks[i].StatusText = "En cola";
                _currentAlbum.Tracks[i].Progress = 0;
            }

            _isDownloading = true;
            _btnDetect.IsEnabled = false;
            _btnPaste.IsEnabled = false;
            _btnOpenAlbumFolder.Visibility = Visibility.Collapsed;
            _lastAlbumFolder = null;
            _overallProgressBar.Value = 0;
            _overallPercentText.Text = "0%";

            _btnDownload.Background = BrushFromHex("#334155");
            _btnDownloadText.Text = "Cancelar";
            _btnDownloadIcon.Data = Geometry.Parse("M6 6l12 12M18 6L6 18");

            AppendLog("==========================================");
            AppendLog("Iniciando descarga: " + _currentAlbum.Title);
            AppendLog("Destino: " + _outputDirectory);

            _downloadCts = new CancellationTokenSource();
            IProgress<DownloadProgressInfo> prog = new Progress<DownloadProgressInfo>(ApplyDownloadProgress);

            try
            {
                Action<string> uiLog = delegate(string line)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { AppendLog(line); }));
                };

                int exitCode = await _service.DownloadAlbumAsync(
                    _currentAlbum,
                    _outputDirectory,
                    prog,
                    uiLog,
                    _downloadCts.Token);

                if (_downloadCts.IsCancellationRequested)
                {
                    MarkRemainingCancelled();
                    SetStatus("Descarga cancelada por el usuario.", "#F59E0B");
                }
                else if (exitCode == 0)
                {
                    for (int i = 0; i < _currentAlbum.Tracks.Count; i++)
                    {
                        if (_currentAlbum.Tracks[i].State != TrackState.Skipped)
                        {
                            _currentAlbum.Tracks[i].State = TrackState.Completed;
                            _currentAlbum.Tracks[i].StatusText = "✓ Listo";
                            _currentAlbum.Tracks[i].Progress = 100;
                        }
                    }

                    // Fallback folder detection if yt-dlp skipped all tracks without emitting Destination:
                    if (string.IsNullOrWhiteSpace(_lastAlbumFolder) || !Directory.Exists(_lastAlbumFolder))
                    {
                        _lastAlbumFolder = FindLatestAlbumFolder(_outputDirectory, _currentAlbum.Title);
                    }

                    if (string.IsNullOrWhiteSpace(_lastAlbumFolder) || !Directory.Exists(_lastAlbumFolder))
                    {
                        uiLog("[post] AVISO: No se pudo localizar la carpeta del álbum en: " + _outputDirectory);
                    }

                    bool movedSuccessfully = false;
                    bool moveFailed = false;

                    if (_config.NormalizeTagsEnabled && !string.IsNullOrWhiteSpace(_lastAlbumFolder) && Directory.Exists(_lastAlbumFolder))
                    {
                        SetStatus("Consultando BBDD y normalizando etiquetas...", "#38BDF8");
                        _overallProgressBar.IsIndeterminate = true;
                        string ffmpegDir = _service.ResolveFfmpegLocation(out ffSrc);
                        _lastAlbumFolder = await _metadataService.NormalizeAlbumTagsAsync(
                            _currentAlbum,
                            _lastAlbumFolder,
                            ffmpegDir,
                            uiLog,
                            _downloadCts.Token);
                    }

                    if (_config.AutoMoveEnabled && !string.IsNullOrWhiteSpace(_lastAlbumFolder) && Directory.Exists(_lastAlbumFolder))
                    {
                        if (string.IsNullOrWhiteSpace(_config.AutoMoveDir))
                        {
                            uiLog("[move] AVISO: 'Mover a red' está activado, pero la ruta está vacía.");
                        }
                        else
                        {
                            SetStatus("Moviendo disco a carpeta de red...", "#38BDF8");
                            _overallProgressBar.IsIndeterminate = true;
                            uiLog("[move] Iniciando envío a: " + _config.AutoMoveDir);
                            try
                            {
                                _lastAlbumFolder = await _service.MoveAlbumFolderAsync(
                                    _lastAlbumFolder,
                                    _config.AutoMoveDir,
                                    uiLog,
                                    _downloadCts.Token);
                                movedSuccessfully = true;
                            }
                            catch (OperationCanceledException)
                            {
                                throw;
                            }
                            catch (Exception moveEx)
                            {
                                moveFailed = true;
                                uiLog("[move] ERROR al mover a red: " + moveEx.Message);
                            }
                        }
                    }

                    _overallProgressBar.IsIndeterminate = false;
                    _overallProgressBar.Value = 100;
                    _overallPercentText.Text = "100%";
                    _btnOpenAlbumFolder.Visibility = Visibility.Visible;

                    if (moveFailed)
                    {
                        SetStatus("Disco descargado y etiquetado, pero falló el envío a red (revisa el registro).", "#F59E0B");
                    }
                    else if (movedSuccessfully)
                    {
                        SetStatus("¡Disco descargado, etiquetado y movido a la carpeta de red!", "#10B981");
                    }
                    else if (_config.NormalizeTagsEnabled)
                    {
                        SetStatus("¡Disco descargado y etiquetado correctamente!", "#10B981");
                    }
                    else
                    {
                        SetStatus("¡Disco descargado completamente en MP3 con su carátula!", "#10B981");
                    }
                }
                else
                {
                    SetStatus(string.Format("yt-dlp finalizó con código {0}. Revisa el registro.", exitCode), "#EF4444");
                }
            }
            catch (OperationCanceledException)
            {
                MarkRemainingCancelled();
                SetStatus("Descarga cancelada.", "#F59E0B");
            }
            catch (Exception ex)
            {
                SetStatus("Error durante la descarga: " + ex.Message, "#EF4444");
                AppendLog("[download] ERROR: " + ex.Message);
            }
            finally
            {
                _overallProgressBar.IsIndeterminate = false;
                _isDownloading = false;
                _btnDetect.IsEnabled = true;
                _btnPaste.IsEnabled = true;
                ResetDownloadButtonVisual();
            }
        }

        private void ApplyDownloadProgress(DownloadProgressInfo info)
        {
            if (info == null || _currentAlbum == null) return;

            if (!string.IsNullOrWhiteSpace(info.DetectedOutputFolder))
            {
                _lastAlbumFolder = info.DetectedOutputFolder;
            }

            if (info.CurrentTrackIndex >= 1 && info.CurrentTrackIndex <= _currentAlbum.Tracks.Count)
            {
                TrackItem track = _currentAlbum.Tracks[info.CurrentTrackIndex - 1];
                if (info.TrackStateUpdate.HasValue)
                {
                    track.State = info.TrackStateUpdate.Value;
                    switch (track.State)
                    {
                        case TrackState.Downloading:
                            track.Progress = info.TrackPercent;
                            track.StatusText = info.TrackPercent > 0
                                ? string.Format("{0:0}%", info.TrackPercent)
                                : "Descargando";
                            break;
                        case TrackState.Processing:
                            track.Progress = 100;
                            track.StatusText = "MP3 + Cover";
                            break;
                        case TrackState.Completed:
                            track.Progress = 100;
                            track.StatusText = "✓ Listo";
                            break;
                        case TrackState.Skipped:
                            track.Progress = 100;
                            track.StatusText = "✓ Existente";
                            break;
                        case TrackState.Error:
                            track.Progress = 0;
                            track.StatusText = "Error";
                            break;
                    }
                }
            }

            double clamped = Math.Max(0, Math.Min(100, info.OverallPercent));
            _overallProgressBar.Value = clamped;
            _overallPercentText.Text = string.Format("{0:0}%", clamped);
            if (!string.IsNullOrWhiteSpace(info.StatusMessage))
            {
                SetStatus(info.StatusMessage, "#F43F5E");
            }
        }

        private void MarkRemainingCancelled()
        {
            if (_currentAlbum == null) return;
            for (int i = 0; i < _currentAlbum.Tracks.Count; i++)
            {
                TrackItem t = _currentAlbum.Tracks[i];
                if (t.State == TrackState.Downloading || t.State == TrackState.Processing || t.State == TrackState.Pending)
                {
                    t.State = TrackState.Error;
                    t.StatusText = "Cancelado";
                }
            }
        }

        private void ResetDownloadButtonVisual()
        {
            _btnDownload.Background = BrushFromHex("#F43F5E");
            _btnDownloadText.Text = "Descargar CD";
            _btnDownloadIcon.Data = Geometry.Parse("M12 3v12m0 0l-4-4m4 4l4-4M4 17v2a2 2 0 002 2h12a2 2 0 002-2v-2");
        }

        private void OnChangeOutputDirClicked(object sender, RoutedEventArgs e)
        {
            using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Selecciona la carpeta donde se guardarán los discos descargados";
                dlg.SelectedPath = Directory.Exists(_outputDirectory) ? _outputDirectory : _service.AppDir;
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    _outputDirectory = dlg.SelectedPath;
                    _outputDirText.Text = FormatDisplayPath(_outputDirectory);
                    _outputDirText.ToolTip = _outputDirectory;
                    SaveCurrentConfig();
                    SetStatus("Carpeta de destino actualizada.", "#10B981");
                }
            }
        }

        private void OnBrowseAutoMoveDirClicked(object sender, RoutedEventArgs e)
        {
            using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Selecciona la carpeta de red o local a la que mover los discos terminados";
                if (!string.IsNullOrWhiteSpace(_autoMoveDirBox.Text) && Directory.Exists(_autoMoveDirBox.Text.Trim()))
                {
                    dlg.SelectedPath = _autoMoveDirBox.Text.Trim();
                }
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    _autoMoveDirBox.Text = dlg.SelectedPath;
                    _chkAutoMove.IsChecked = true;
                    UpdateAutoMoveUiState();
                    SaveCurrentConfig();
                    SetStatus("Carpeta de red actualizada.", "#10B981");
                }
            }
        }

        private void UpdateAutoMoveUiState()
        {
            if (_chkAutoMove == null || _autoMoveDirBox == null || _btnBrowseAutoMove == null) return;
            bool enabled = _chkAutoMove.IsChecked == true;
            _autoMoveDirBox.IsEnabled = enabled;
            _autoMoveDirBox.Opacity = enabled ? 1.0 : 0.45;
            _btnBrowseAutoMove.IsEnabled = true;
        }

        private void SaveCurrentConfig()
        {
            if (_config == null) _config = new AppConfig();
            _config.OutputDir = _outputDirectory;
            if (_chkNormalizeTags != null) _config.NormalizeTagsEnabled = _chkNormalizeTags.IsChecked == true;
            if (_chkAutoMove != null) _config.AutoMoveEnabled = _chkAutoMove.IsChecked == true;
            if (_autoMoveDirBox != null) _config.AutoMoveDir = _autoMoveDirBox.Text != null ? _autoMoveDirBox.Text.Trim() : string.Empty;
            _service.SaveConfig(_config);
        }

        private static string FindLatestAlbumFolder(string outputDir, string albumTitle)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(outputDir) || !Directory.Exists(outputDir)) return null;
                string[] dirs = Directory.GetDirectories(outputDir);
                string best = null;
                DateTime bestTime = DateTime.MinValue;
                for (int i = 0; i < dirs.Length; i++)
                {
                    string name = System.IO.Path.GetFileName(dirs[i]);
                    if (!string.IsNullOrWhiteSpace(albumTitle) &&
                        name.IndexOf(albumTitle, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        DateTime wt = Directory.GetLastWriteTimeUtc(dirs[i]);
                        if (wt > bestTime)
                        {
                            bestTime = wt;
                            best = dirs[i];
                        }
                    }
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                _rootBorder.Margin = new Thickness(7);
                _maximizeGlyph.Text = "❐";
                _btnMaximize.ToolTip = "Restaurar";
            }
            else
            {
                _rootBorder.Margin = new Thickness(0);
                _maximizeGlyph.Text = "□";
                _btnMaximize.ToolTip = "Maximizar";
            }
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_detectCts != null) _detectCts.Cancel();
            if (_downloadCts != null) _downloadCts.Cancel();
            if (_updateCts != null) _updateCts.Cancel();
            if (_ffmpegCts != null) _ffmpegCts.Cancel();
            if (_denoCts != null) _denoCts.Cancel();
        }

        private void AppendLog(string line)
        {
            if (_logBuffer.Length > 32000)
            {
                _logBuffer.Remove(0, _logBuffer.Length - 16000);
            }
            _logBuffer.AppendLine(line);
            _logBox.Text = _logBuffer.ToString();
            _logBox.ScrollToEnd();
        }

        private void SetStatus(string text, string dotHex)
        {
            _statusText.Text = text;
            _statusDot.Fill = BrushFromHex(dotHex);
        }

        private string FormatDisplayPath(string fullPath)
        {
            string appDir = _service.AppDir;
            if (fullPath.StartsWith(appDir + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return ".\\" + fullPath.Substring(appDir.Length + 1);
            }
            return fullPath;
        }

        private static void OpenFolderInExplorer(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = string.Format("\"{0}\"", path),
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private static void OpenUrlInBrowser(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private static string FirstLine(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            int idx = s.IndexOfAny(new[] { '\r', '\n' });
            return idx > 0 ? s.Substring(0, idx).Trim() : s.Trim();
        }

        private static TextBlock CreateHeaderLabel(string text, int col, TextAlignment align)
        {
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#64748B"),
                TextAlignment = align
            };
            Grid.SetColumn(tb, col);
            return tb;
        }

        private static System.Windows.Shapes.Path CreatePathIcon(string geometryData, double size, Brush fill)
        {
            return new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(geometryData),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Fill = fill,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static Grid CreateCassetteLogo(double size)
        {
            double w = size;
            double h = Math.Round(size * 0.68);
            Grid g = new Grid { Width = w, Height = h, VerticalAlignment = VerticalAlignment.Center };

            // Outer cassette shell
            Border shell = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = new CornerRadius(Math.Max(3, size * 0.10)),
                Background = BrushFromHex("#222636"),
                BorderBrush = BrushFromHex("#454D69"),
                BorderThickness = new Thickness(Math.Max(1.0, size * 0.035))
            };
            g.Children.Add(shell);

            // Coral/rose label
            Border label = new Border
            {
                Width = w * 0.80,
                Height = h * 0.52,
                CornerRadius = new CornerRadius(Math.Max(2, size * 0.05)),
                Background = BrushFromHex("#F43F5E"),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, h * 0.13, 0, 0)
            };

            // Inner dark tape window + reels
            Border window = new Border
            {
                Width = w * 0.56,
                Height = h * 0.30,
                CornerRadius = new CornerRadius(Math.Max(1.5, size * 0.04)),
                Background = BrushFromHex("#12141C"),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            Grid reels = new Grid();
            reels.ColumnDefinitions.Add(new ColumnDefinition());
            reels.ColumnDefinitions.Add(new ColumnDefinition());

            double reelSize = Math.Max(4, h * 0.21);
            double holeSize = Math.Max(1.5, reelSize * 0.42);
            for (int i = 0; i < 2; i++)
            {
                Grid r = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                r.Children.Add(new Ellipse { Width = reelSize, Height = reelSize, Fill = BrushFromHex("#F4F4F5") });
                r.Children.Add(new Ellipse { Width = holeSize, Height = holeSize, Fill = BrushFromHex("#12141C") });
                Grid.SetColumn(r, i);
                reels.Children.Add(r);
            }
            window.Child = reels;
            label.Child = window;
            g.Children.Add(label);

            // Bottom trapezoid bridge
            Border bridge = new Border
            {
                Width = w * 0.52,
                Height = h * 0.20,
                CornerRadius = new CornerRadius(Math.Max(1, size * 0.03), Math.Max(1, size * 0.03), 0, 0),
                Background = BrushFromHex("#151822"),
                BorderBrush = BrushFromHex("#3A4159"),
                BorderThickness = new Thickness(Math.Max(0.8, size * 0.02), Math.Max(0.8, size * 0.02), Math.Max(0.8, size * 0.02), 0),
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            g.Children.Add(bridge);

            return g;
        }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            SolidColorBrush b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        private static SolidColorBrush BrushFromArgb(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }
    }
}
